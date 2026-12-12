using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Scpp.Shared.Api.Authentication;

/// <summary>
/// Bearer-token authentication: tokens are issued by the auth API and verified offline against its published keys.
/// Every endpoint requires a signed-in user who names an e-mail address unless it opts out, and a host adds policies for the
/// permissions that managing needs.
/// </summary>
public static class ApiAuthentication
{
    /// <summary>The named HTTP client that fetches the key set, so tests can replace the auth API.</summary>
    public const string JwksClient = "auth-jwks";

    private const string Algorithm = SecurityAlgorithms.EcdsaSha256;
    private const string TokenType = "at+jwt";
    private const string LogCategory = "Scpp.Shared.Api.Authentication";

    /// <summary>
    /// Adds the bearer-token scheme and a fallback policy that requires a signed-in user with an e-mail address. The host still has
    /// to call <c>UseAuthentication</c> and <c>UseAuthorization</c>, and opt routes out with <c>AllowAnonymous</c>.
    /// </summary>
    /// <param name="builder">The host builder, whose configuration already holds the settings.</param>
    /// <param name="section">The configuration section of the issuer and the audience, such as <c>Booking:Auth</c>.</param>
    /// <exception cref="InvalidOperationException">The settings are missing or not allowed; the host does not start.</exception>
    public static void AddBearerAuthentication(this WebApplicationBuilder builder, string section)
    {
        var settings = BearerAuthenticationSettings.Load(builder.Configuration, builder.Environment, section);
        builder.Services.AddSingleton(settings);
        builder.Services.AddHttpClient(JwksClient, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddSingleton<IConfigurationManager<OpenIdConnectConfiguration>>(CreateKeyManager);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IConfigurationManager<OpenIdConnectConfiguration>, BearerAuthenticationSettings>(Configure);
        builder.Services.AddAuthorization(options =>
            // Everything needs a signed-in user whose token names them: a request is always made by someone with an e-mail address.
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireAssertion(BearerPolicies.HasEmail).Build());
    }

    /// <summary>
    /// Adds a policy for signed-in users whose token holds the permission that the setting at <paramref name="permissionSetting"/> names.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="policy">The name routes use in <c>RequireAuthorization</c>.</param>
    /// <param name="permissionSetting">The configuration key of the permission, such as <c>Booking:ManagePermission</c>.</param>
    /// <exception cref="InvalidOperationException">The setting is missing or not a permission name; the host does not start.</exception>
    public static void AddPermissionPolicy(this WebApplicationBuilder builder, string policy, string permissionSetting) =>
        builder.AddPermissionPolicy(policy, permissionSetting, ApiPermission.Required(builder.Configuration, permissionSetting));

    /// <summary>
    /// Adds a policy for signed-in users whose token holds the permission that the setting at <paramref name="permissionSetting"/>
    /// names, or <paramref name="defaultPermission"/> when the setting is absent.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="policy">The name routes use in <c>RequireAuthorization</c>.</param>
    /// <param name="permissionSetting">The configuration key of the permission.</param>
    /// <param name="defaultPermission">The permission when the setting is absent.</param>
    /// <exception cref="InvalidOperationException">The setting is not a permission name; the host does not start.</exception>
    public static void AddPermissionPolicy(this WebApplicationBuilder builder, string policy, string permissionSetting, string defaultPermission)
    {
        var permission = ApiPermission.OrDefault(builder.Configuration, permissionSetting, defaultPermission);
        builder.Services.AddAuthorization(options => options.AddPolicy(policy, policyBuilder => policyBuilder
            .RequireAuthenticatedUser()
            .RequireAssertion(BearerPolicies.HasEmail)
            .RequireClaim(BearerPolicies.PermissionsClaim, permission)));
    }

    private static ConfigurationManager<OpenIdConnectConfiguration> CreateKeyManager(IServiceProvider services)
    {
        var settings = services.GetRequiredService<BearerAuthenticationSettings>();
        return new ConfigurationManager<OpenIdConnectConfiguration>(
            settings.JwksUri.AbsoluteUri,
            new JwksConfigurationRetriever(settings.IssuerValue),
            new HttpDocumentRetriever(services.GetRequiredService<IHttpClientFactory>().CreateClient(JwksClient))
            {
                RequireHttps = settings.JwksUri.Scheme == Uri.UriSchemeHttps,
            })
        {
            // An unknown key id (after a rotation) refreshes the keys, at most once a minute.
            AutomaticRefreshInterval = TimeSpan.FromHours(1),
            RefreshInterval = TimeSpan.FromMinutes(1),
        };
    }

    private static void Configure(
        JwtBearerOptions options, IConfigurationManager<OpenIdConnectConfiguration> keys, BearerAuthenticationSettings settings)
    {
        options.MapInboundClaims = false;
        options.ConfigurationManager = keys;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = settings.IssuerValue,
            ValidAudience = settings.AudienceValue,
            ValidAlgorithms = [Algorithm],
            ValidTypes = [TokenType],
            NameClaimType = BearerPolicies.EmailClaim,
            ClockSkew = BearerTokenChecks.ClockSkew,
            // A token must name a key the auth API publishes; without a key id it is not tried against every key.
            TryAllIssuerSigningKeys = false,
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context => {
                var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
                if (context.SecurityToken is not JsonWebToken token || BearerTokenChecks.Refusal(token, now) is not { } reason) {
                    return Task.CompletedTask;
                }

                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory)
                    .LogInformation("Bearer token refused for {Reason}", reason);
                context.Fail("The token does not have the shape of a token of the auth API.");
                return Task.CompletedTask;
            },
            // The reason only: the token and its claims are never logged.
            OnAuthenticationFailed = context => {
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(LogCategory)
                    .LogInformation("Bearer token rejected with {FailureType}", context.Exception.GetType().Name);
                return Task.CompletedTask;
            },
        };
    }
}

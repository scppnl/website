using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Scpp.Foundation.Access.Api.Configuration;

namespace Scpp.Foundation.Access.Api.Authentication;

/// <summary>
/// Bearer-token authentication: tokens are issued by the auth API and verified offline against its published keys.
/// Every endpoint requires a signed-in user unless it opts out; managing requests also requires a permission.
/// </summary>
internal static class AccessAuthentication
{
    /// <summary>The named HTTP client that fetches the key set, so tests can replace the auth API.</summary>
    internal const string JwksClient = "auth-jwks";

    private const string Algorithm = SecurityAlgorithms.EcdsaSha256;
    private const string TokenType = "at+jwt";

    /// <summary>
    /// Registers the services only. The settings are read from the container when they are first needed, so a host (or a
    /// test) can still change the configuration and replace the HTTP client after this has run.
    /// </summary>
    internal static void AddBearerAuthentication(this WebApplicationBuilder builder)
    {
        builder.Services.AddHttpClient(JwksClient, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddSingleton<IConfigurationManager<OpenIdConnectConfiguration>>(CreateKeyManager);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IConfigurationManager<OpenIdConnectConfiguration>, AccessSettings>(Configure);
        builder.Services.AddAuthorization();
        builder.Services.AddOptions<AuthorizationOptions>().Configure<AccessSettings>(ConfigureAuthorization);
    }

    private static ConfigurationManager<OpenIdConnectConfiguration> CreateKeyManager(IServiceProvider services)
    {
        var settings = services.GetRequiredService<AccessSettings>();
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

    private static void ConfigureAuthorization(AuthorizationOptions options, AccessSettings settings)
    {
        // Everything needs a signed-in user whose token names them: a request is always made by someone with an e-mail address.
        options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireAssertion(AccessPolicies.HasEmail).Build();
        options.AddPolicy(AccessPolicies.Manage, policy => policy
            .RequireAuthenticatedUser()
            .RequireAssertion(AccessPolicies.HasEmail)
            .RequireClaim(AccessPolicies.PermissionsClaim, settings.ManagePermission));
    }

    private static void Configure(JwtBearerOptions options, IConfigurationManager<OpenIdConnectConfiguration> keys, AccessSettings settings)
    {
        options.MapInboundClaims = false;
        options.ConfigurationManager = keys;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = settings.IssuerValue,
            ValidAudience = settings.AudienceValue,
            ValidAlgorithms = [Algorithm],
            ValidTypes = [TokenType],
            NameClaimType = "email",
            ClockSkew = AccessTokenChecks.ClockSkew,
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
                if (context.SecurityToken is not JsonWebToken token || AccessTokenChecks.Refusal(token, now) is not { } reason) {
                    return Task.CompletedTask;
                }

                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Scpp.Foundation.Access.Api.Authentication")
                    .LogInformation("Bearer token refused for {Reason}", reason);
                context.Fail("The token does not have the shape of a token of the auth API.");
                return Task.CompletedTask;
            },
            // The reason only: the token and its claims are never logged.
            OnAuthenticationFailed = context => {
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Scpp.Foundation.Access.Api.Authentication")
                    .LogInformation("Bearer token rejected with {FailureType}", context.Exception.GetType().Name);
                return Task.CompletedTask;
            },
        };
    }
}

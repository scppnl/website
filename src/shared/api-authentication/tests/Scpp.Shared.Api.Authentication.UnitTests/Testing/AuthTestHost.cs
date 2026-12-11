using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Scpp.Shared.Api.Authentication.UnitTests.Testing;

/// <summary>
/// A small host that uses the library the way an API does: a public route, a route for any signed-in user and a route for
/// holders of a permission, listening on loopback with the auth API's key set replaced.
/// </summary>
internal sealed class AuthTestHost : IAsyncDisposable
{
    internal const string Issuer = "https://auth.example.org";
    internal const string Audience = "https://api.example.org";
    internal const string ManagePermission = "things.manage";
    internal const string AuthSection = "Things:Auth";
    internal const string PermissionSetting = "Things:ManagePermission";
    internal const string ManagePolicy = "manage-things";

    internal const string PublicPath = "/public";
    internal const string MePath = "/me";
    internal const string ManagePath = "/manage";

    private readonly WebApplication app;
    private readonly HttpClient client;

    private AuthTestHost(WebApplication app, HttpClient client, JwksStub jwks, LogCollector logs)
    {
        this.app = app;
        this.client = client;
        Jwks = jwks;
        Logs = logs;
    }

    internal JwksStub Jwks { get; }

    internal LogCollector Logs { get; }

    internal static async Task<AuthTestHost> StartAsync(Action<WebApplicationBuilder>? configure = null)
    {
        var jwks = new JwksStub();
        var logs = new LogCollector();
        var builder = WebApplication.CreateSlimBuilder(["--urls", "http://127.0.0.1:0", "--environment", "Testing"]);
        builder.Configuration[$"{AuthSection}:Issuer"] = Issuer;
        builder.Configuration[$"{AuthSection}:Audience"] = Audience;
        builder.Configuration[PermissionSetting] = ManagePermission;
        configure?.Invoke(builder);
        builder.Logging.AddProvider(logs);
        builder.AddBearerAuthentication(AuthSection);
        builder.AddPermissionPolicy(ManagePolicy, PermissionSetting);
        builder.Services.AddHttpClient(ApiAuthentication.JwksClient).ConfigurePrimaryHttpMessageHandler(() => jwks);
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet(PublicPath, () => "public").AllowAnonymous();
        app.MapGet(MePath, (HttpContext context) => context.User.EmailAddress());
        app.MapGet(ManagePath, () => "managed").RequireAuthorization(ManagePolicy);
        await app.StartAsync();
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(app.Urls.Single()),
        };
        return new(app, client, jwks, logs);
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    /// <summary>Sends a request; <paramref name="authorization"/> is the whole header value.</summary>
    internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? authorization = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (authorization is not null) {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return await client.SendAsync(request);
    }

    internal Task<HttpResponseMessage> SendWithTokenAsync(HttpMethod method, string path, string token, string? json = null) =>
        json is null ? SendAsync(method, path, "Bearer " + token) : SendWithBodyAsync(method, path, token, json);

    private async Task<HttpResponseMessage> SendWithBodyAsync(HttpMethod method, string path, string token, string json)
    {
        using var request = new HttpRequestMessage(method, path)
        {
            Content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
        };
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        return await client.SendAsync(request);
    }
}

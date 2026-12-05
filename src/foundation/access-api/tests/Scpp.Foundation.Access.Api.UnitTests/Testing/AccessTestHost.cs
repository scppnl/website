using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Access.Api.Authentication;
using Serilog.Core;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>The real host, listening on loopback, with the auth API's key set and logging replaced.</summary>
internal sealed class AccessTestHost : IAsyncDisposable
{
    internal const string Issuer = "https://auth.example.org";
    internal const string Audience = "https://api.example.org";
    internal const string FrontendOrigin = "https://frontend.example.org";
    internal const string ManagePermission = "access-requests.manage";

    internal const string SubmitBody = """{"locks":["voordeur-grote-gebouw"],"start":"2026-12-12T10:00","end":"2026-12-12T12:00","reason":"Opruimen na de kerstmarkt"}""";
    internal const string DecisionBody = """{"outcome":"approved","comment":"Veel plezier","notify":true}""";

    private readonly WebApplication app;
    private readonly HttpClient client;

    private AccessTestHost(WebApplication app, HttpClient client, JwksStub jwks, CollectingSink sink)
    {
        this.app = app;
        this.client = client;
        Jwks = jwks;
        Sink = sink;
    }

    internal JwksStub Jwks { get; }

    internal CollectingSink Sink { get; }

    internal static async Task<AccessTestHost> StartAsync(Action<WebApplicationBuilder>? configure = null)
    {
        var jwks = new JwksStub();
        var sink = new CollectingSink();
        var app = AccessApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            Configure(builder);
            builder.Services.AddSingleton<ILogEventSink>(sink);
            builder.Services.AddHttpClient(AccessAuthentication.JwksClient).ConfigurePrimaryHttpMessageHandler(() => jwks);
            configure?.Invoke(builder);
        });
        await app.StartAsync();
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(app.Urls.Single()),
        };
        return new(app, client, jwks, sink);
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    /// <summary>Sends a request. A JSON body is sent as given; <paramref name="authorization"/> is the whole header value.</summary>
    internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? authorization = null, string? json = null, string? origin = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (authorization is not null) {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        if (origin is not null) {
            request.Headers.Add("Origin", origin);
        }

        if (json is not null) {
            request.Content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        }

        return await client.SendAsync(request);
    }

    /// <summary>Sends a request with a bearer token, and a valid body when the route takes one.</summary>
    internal Task<HttpResponseMessage> SendWithTokenAsync(HttpMethod method, string path, string token, string? json = null, string? origin = null) =>
        SendAsync(method, path, "Bearer " + token, json ?? BodyFor(method, path), origin);

    /// <summary>A CORS preflight, as a browser sends it before a cross-origin request that carries an Authorization header.</summary>
    internal async Task<HttpResponseMessage> PreflightAsync(string path, string origin, string method)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");
        return await client.SendAsync(request);
    }

    /// <summary>A valid body for the routes that take one, so a test about access is not answered by a binding error first.</summary>
    internal static string? BodyFor(HttpMethod method, string path) =>
        method == HttpMethod.Post && path == "/access-requests" ? SubmitBody :
        method == HttpMethod.Put && path.EndsWith("/decision", StringComparison.Ordinal) ? DecisionBody : null;

    private static void Configure(WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        configuration["Access:Auth:Issuer"] = Issuer;
        configuration["Access:Auth:Audience"] = Audience;
        configuration["Cors:AllowedOrigins:0"] = FrontendOrigin;
    }
}

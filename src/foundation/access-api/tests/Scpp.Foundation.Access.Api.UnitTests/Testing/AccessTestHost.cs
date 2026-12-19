using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Firestore;
using Scpp.Shared.Gmail;
using Serilog.Core;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>The real host, listening on loopback, with the auth API's key set and logging replaced.</summary>
internal sealed class AccessTestHost : IAsyncDisposable
{
    internal const string Issuer = "https://auth.example.org";
    internal const string Audience = "https://api.example.org";
    internal const string FrontendOrigin = "https://frontend.example.org";
    internal const string ManagePermission = "access-requests.manage";

    internal const string ProjectId = "test-project";
    internal const string Reason = "Opruimen na de kerstmarkt";

    /// <summary>Passed as <c>ifMatch</c> to send no <c>If-Match</c> header at all.</summary>
    internal const string NoIfMatch = "<none>";

    internal const string From = "noreply@blokhutdewildert.nl";

    /// <summary>The From header of every mail the API sends: the sender name in front of <see cref="From"/>.</summary>
    internal const string FromHeader = "\"Blokhut De Wildert\" <noreply@blokhutdewildert.nl>";

    internal const string ReplyTo = "bestuur@blokhutdewildert.nl";
    internal const string BoardTo = "bestuur@blokhutdewildert.nl";
    internal const string ManageUrl = "https://blokhutdewildert.nl/beheer/toegangsaanvragen";
    internal const string GmailCredentials = """{"client_id":"test-client","client_secret":"test-secret","refresh_token":"test-refresh"}""";

    internal const string DecisionBody = """{"outcome":"approved","comment":"Veel plezier","notify":true}""";

    private readonly WebApplication app;
    private readonly HttpClient client;

    private AccessTestHost(WebApplication app, HttpClient client, (JwksStub Jwks, GoogleCloudStub Cloud, GmailStub Gmail, BoldStub Bold, CollectingSink Sink, FakeBookedSlots Slots) stubs)
    {
        this.app = app;
        this.client = client;
        Jwks = stubs.Jwks;
        Cloud = stubs.Cloud;
        Gmail = stubs.Gmail;
        Bold = stubs.Bold;
        Sink = stubs.Sink;
        Slots = stubs.Slots;
    }

    /// <summary>A valid submission: one lock, starting a week from now and lasting two hours.</summary>
    internal static string SubmitBody => SubmitJson(DateTimeOffset.UtcNow.AddDays(7), TimeSpan.FromHours(2));

    /// <summary>A submission starting at <paramref name="start"/>, as the frontend sends it (UTC, with a <c>Z</c>).</summary>
    internal static string SubmitJson(DateTimeOffset start, TimeSpan duration, string reason = Reason) =>
        $$"""{"category":"kamp","locks":["voordeur-grote-gebouw","magazijn-buitendeur"],"start":"{{Instant(start)}}","end":"{{Instant(start + duration)}}","reason":"{{reason}}"}""";

    internal static string Instant(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    internal JwksStub Jwks { get; }

    internal GoogleCloudStub Cloud { get; }

    /// <summary>Google's mail side: the messages it accepted, and what it should refuse.</summary>
    internal GmailStub Gmail { get; }

    /// <summary>Bold's side: its users and shares, and everything the API asked of it.</summary>
    internal BoldStub Bold { get; }

    /// <summary>The dayparts the booking API holds for reservations: none unless a test holds some.</summary>
    internal FakeBookedSlots Slots { get; }

    internal CollectingSink Sink { get; }

    /// <summary>Everything that was logged, as one text: messages, properties and exceptions.</summary>
    internal string LogText() => string.Join('\n', Sink.Events.Select(logEvent =>
        logEvent.RenderMessage() + " " + string.Join(' ', logEvent.Properties.Select(pair => $"{pair.Key}={pair.Value}")) + " " + logEvent.Exception));

    /// <summary>Every route the host maps, to check that none skips the access rules.</summary>
    internal IReadOnlyList<RouteEndpoint> Routes =>
        [.. app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

    /// <summary>
    /// The host with the real reader of the booking API's slot documents, which reads <see cref="GoogleCloudStub.Slots"/> through the
    /// stub Firestore, instead of the in-memory <see cref="Slots"/>.
    /// </summary>
    internal static Task<AccessTestHost> StartWithFirestoreSlotsAsync() =>
        StartAsync(builder => builder.Services.AddSingleton<IBookedSlotReader, FirestoreBookedSlotReader>());

    internal static async Task<AccessTestHost> StartAsync(Action<WebApplicationBuilder>? configure = null)
    {
        var jwks = new JwksStub();
        var cloud = new GoogleCloudStub();
        var gmail = new GmailStub();
        var bold = new BoldStub();
        var sink = new CollectingSink();
        var slots = new FakeBookedSlots();
        var app = AccessApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            Configure(builder);
            builder.Services.AddSingleton<ILogEventSink>(sink);
            builder.Services.AddSingleton<IBookedSlotReader>(slots);
            // Applied after the registration of the authentication library, which happens when the API is built and would otherwise win.
            builder.Services.PostConfigure<HttpClientFactoryOptions>(ApiAuthentication.JwksClient,
                options => options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = jwks));
            builder.Services.AddHttpClient(FirestoreClients.Rest).ConfigurePrimaryHttpMessageHandler(() => cloud);
            builder.Services.AddHttpClient(FirestoreClients.Metadata).ConfigurePrimaryHttpMessageHandler(() => cloud);
            builder.Services.AddHttpClient(GmailClients.OAuth).ConfigurePrimaryHttpMessageHandler(() => gmail);
            builder.Services.AddHttpClient(GmailClients.Send).ConfigurePrimaryHttpMessageHandler(() => gmail);
            builder.Services.AddHttpClient(BoldEndpoints.Client).ConfigurePrimaryHttpMessageHandler(() => bold);
            configure?.Invoke(builder);
        });
        await app.StartAsync();
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(app.Urls.Single()),
        };
        return new(app, client, (jwks, cloud, gmail, bold, sink, slots));
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        // Whatever a test is about, the API never creates or changes a user in Bold, and never asks anything else of it.
        Bold.AssertNothingForbidden();
    }

    /// <summary>Sends a request. A JSON body is sent as given; <paramref name="authorization"/> is the whole header value.</summary>
    internal async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, string? authorization = null, string? json = null, string? origin = null, string? ifMatch = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (authorization is not null) {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        if (ifMatch is not null && ifMatch != NoIfMatch) {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        if (origin is not null) {
            request.Headers.Add("Origin", origin);
        }

        if (json is not null) {
            request.Content = new StringContent(json, Encoding.UTF8, new MediaTypeHeaderValue("application/json"));
        }

        return await client.SendAsync(request);
    }

    /// <summary>
    /// Sends a request with a bearer token, and a valid body when the route takes one. A change to a decision names the version
    /// the stored request has now, like a manager who has just loaded it, unless <paramref name="ifMatch"/> says otherwise (a
    /// header value as it is sent, or <see cref="NoIfMatch"/> to leave it out).
    /// </summary>
    internal Task<HttpResponseMessage> SendWithTokenAsync(
        HttpMethod method, string path, string token, string? json = null, string? origin = null, string? ifMatch = null) =>
        SendAsync(method, path, "Bearer " + token, json ?? BodyFor(method, path), origin, ifMatch ?? CurrentIfMatch(method, path));

    /// <summary>The <c>If-Match</c> of a manager who has the request as it is stored now; null for requests that take none.</summary>
    internal string? CurrentIfMatch(HttpMethod method, string path)
    {
        if ((method != HttpMethod.Put && method != HttpMethod.Delete) ||
            !(path.EndsWith("/decision", StringComparison.Ordinal) || path.EndsWith("/lock-access", StringComparison.Ordinal))) {
            return null;
        }

        // /access/requests/{id}/decision: the id is the segment in front of the last one.
        var id = path.Split('/')[^2];
        return Quoted(Cloud.Revision(id) ?? "unknown");
    }

    /// <summary>A revision as an <c>If-Match</c> header carries it: one strong entity tag.</summary>
    internal static string Quoted(string revision) => $"\"{revision}\"";

    /// <summary>A CORS preflight, as a browser sends it before a cross-origin request that carries an Authorization header.</summary>
    internal async Task<HttpResponseMessage> PreflightAsync(string path, string origin, string method)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,if-match");
        return await client.SendAsync(request);
    }

    /// <summary>A valid body for the routes that take one, so a test about access is not answered by a binding error first.</summary>
    internal static string? BodyFor(HttpMethod method, string path) =>
        method == HttpMethod.Post && path == "/access/requests" ? SubmitBody :
        method == HttpMethod.Put && path.EndsWith("/decision", StringComparison.Ordinal) ? DecisionBody : null;

    private static void Configure(WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        configuration["Access:Auth:Issuer"] = Issuer;
        configuration["Access:Auth:Audience"] = Audience;
        configuration["Access:Firestore:ProjectId"] = ProjectId;
        configuration["AccessEmail:From"] = From;
        configuration["AccessEmail:ReplyTo"] = ReplyTo;
        configuration["AccessEmail:BoardTo"] = BoardTo;
        configuration["AccessEmail:ManageUrl"] = ManageUrl;
        configuration["ACCESS_GMAIL_OAUTH_JSON"] = GmailCredentials;
        configuration["ACCESS_BOLD_API_KEY_JSON"] = BoldStub.ApiKeyJson;
        configuration["Bold:OrganizationId"] = BoldStub.OrganizationId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (lockId, device) in Enum.GetValues<AccessLockId>().Zip(BoldStub.Devices)) {
            configuration[$"Bold:Devices:{lockId}"] = device.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        configuration["Cors:AllowedOrigins:0"] = FrontendOrigin;
    }
}

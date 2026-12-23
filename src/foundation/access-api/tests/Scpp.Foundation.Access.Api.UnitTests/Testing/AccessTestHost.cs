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
using Scpp.Shared.GoogleGroups;
using Serilog.Core;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal sealed class AccessTestHost : IAsyncDisposable
{
    internal const string Issuer = "https://auth.example.org";
    internal const string Audience = "https://api.example.org";
    internal const string FrontendOrigin = "https://frontend.example.org";
    internal const string ManagePermission = "access-requests.manage";

    internal const string ProjectId = "test-project";
    internal const string Reason = "Opruimen na de kerstmarkt";

    internal const string NoIfMatch = "<none>";

    internal const string From = "noreply@blokhutdewildert.nl";

    internal const string FromHeader = "\"Blokhut De Wildert\" <noreply@blokhutdewildert.nl>";

    internal const string ReplyTo = "bestuur@blokhutdewildert.nl";
    internal const string BoardTo = "bestuur@blokhutdewildert.nl";
    internal const string ManageUrl = "https://blokhutdewildert.nl/beheer/toegangsaanvragen";
    internal const string GmailCredentials = """{"client_id":"test-client","client_secret":"test-secret","refresh_token":"test-refresh"}""";

    internal const string DecisionBody = """{"outcome":"approved","comment":"Veel plezier","notify":true}""";

    internal const string PolicyBody =
        """{"mode":"review","groups":[],"monthlyLimit":2,"days":[0,1,2],"start":540,"end":1020,"maximumDuration":240,"locks":["voordeur-grote-gebouw"],"allowOvernight":false}""";

    private readonly WebApplication app;
    private readonly HttpClient client;

    private AccessTestHost(WebApplication app, HttpClient client, (JwksStub Jwks, GoogleCloudStub Cloud, GmailStub Gmail, BoldStub Bold, CollectingSink Sink, FakeBookedSlots Slots, GroupsStub Groups) stubs)
    {
        this.app = app;
        this.client = client;
        Jwks = stubs.Jwks;
        Cloud = stubs.Cloud;
        Gmail = stubs.Gmail;
        Bold = stubs.Bold;
        Sink = stubs.Sink;
        Slots = stubs.Slots;
        Groups = stubs.Groups;
    }

    internal static string SubmitBody => SubmitJson(DateTimeOffset.UtcNow.AddDays(7), TimeSpan.FromHours(2));

    internal static string SubmitJson(DateTimeOffset start, TimeSpan duration, string reason = Reason) =>
        $$"""{"category":"kamp","locks":["voordeur-grote-gebouw","magazijn-buitendeur"],"start":"{{Instant(start)}}","end":"{{Instant(start + duration)}}","reason":"{{reason}}"}""";

    internal static string Instant(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);

    internal JwksStub Jwks { get; }

    internal GoogleCloudStub Cloud { get; }

    internal GmailStub Gmail { get; }

    internal BoldStub Bold { get; }

    internal FakeBookedSlots Slots { get; }

    internal CollectingSink Sink { get; }

    internal GroupsStub Groups { get; }

    internal string LogText() => string.Join('\n', Sink.Events.Select(logEvent =>
        logEvent.RenderMessage() + " " + string.Join(' ', logEvent.Properties.Select(pair => $"{pair.Key}={pair.Value}")) + " " + logEvent.Exception));

    internal IReadOnlyList<RouteEndpoint> Routes =>
        [.. app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()];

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
        var groups = new GroupsStub();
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
            builder.Services.AddHttpClient(GoogleGroupsClients.Cloud).ConfigurePrimaryHttpMessageHandler(() => groups);
            configure?.Invoke(builder);
        });
        await app.StartAsync();
        var client = new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(app.Urls.Single()),
        };
        return new(app, client, (jwks, cloud, gmail, bold, sink, slots, groups));
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
        // Whatever a test is about, the API never creates or changes a user in Bold, and never asks anything else of it.
        Bold.AssertNothingForbidden();
    }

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

    internal Task<HttpResponseMessage> SendWithTokenAsync(
        HttpMethod method, string path, string token, string? json = null, string? origin = null, string? ifMatch = null) =>
        SendAsync(method, path, "Bearer " + token, json ?? BodyFor(method, path), origin, ifMatch ?? CurrentIfMatch(method, path));

    internal string? CurrentIfMatch(HttpMethod method, string path)
    {
        if (method == HttpMethod.Put && path.StartsWith("/access/policies/", StringComparison.Ordinal)) {
            return Quoted(Cloud.Policies.Revision(path.Split('/')[^1]) ?? "unsaved");
        }

        if ((method != HttpMethod.Put && method != HttpMethod.Delete) ||
            !(path.EndsWith("/decision", StringComparison.Ordinal) || path.EndsWith("/lock-access", StringComparison.Ordinal))) {
            return null;
        }

        // /access/requests/{id}/decision: the id is the segment in front of the last one.
        var id = path.Split('/')[^2];
        return Quoted(Cloud.Revision(id) ?? "unknown");
    }

    internal static string Quoted(string revision) => $"\"{revision}\"";

    internal async Task<HttpResponseMessage> PreflightAsync(string path, string origin, string method)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type,if-match");
        return await client.SendAsync(request);
    }

    /// <summary>So a test about access is not answered by a binding error first.</summary>
    internal static string? BodyFor(HttpMethod method, string path) =>
        method == HttpMethod.Post && path == "/access/requests" ? SubmitBody :
        method == HttpMethod.Put && path.EndsWith("/decision", StringComparison.Ordinal) ? DecisionBody :
        method == HttpMethod.Put && path.StartsWith("/access/policies/", StringComparison.Ordinal) ? PolicyBody : null;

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

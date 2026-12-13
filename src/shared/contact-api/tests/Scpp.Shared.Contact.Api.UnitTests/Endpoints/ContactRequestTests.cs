using Scpp.Shared.Contact.Models;
using Scpp.Shared.Contact.Api.UnitTests.Email;
using Scpp.Shared.Gmail;
using Microsoft.Extensions.Configuration;
using Scpp.Shared.Contact.Infrastructure.Verification;
using Scpp.Shared.Contact.Api.UnitTests.Testing;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;

namespace Scpp.Shared.Contact.Api.UnitTests.Endpoints;

[TestClass]
public sealed class ContactRequestTests
{
    private WebApplication app = null!;
    private HttpClient client = null!;
    private readonly RequestLogs logs = new();
    private readonly SiteverifyStub siteverify = new();
    private readonly GmailHttpStub gmail = new();
    private static ContactRequest Valid(string source = "foundation") =>
        new() {
            Source = source, Name = " Jan Jansen ", Email = " jan@example.nl ", Message = " Hello\nworld ",
            ChildName = source == "association" ? " Piet " : null,
            Phone = source == "foundation" ? " 0164 123456 " : null,
            Subject = source == "foundation" ? "question" : null, TurnstileToken = "test-token"
        };

    [TestInitialize]
    public async Task Start()
    {
        app = ContactApi.Build(["--urls", "http://127.0.0.1:0", "--Cors:AllowedOrigins:0", "http://localhost:4173",
            "--CONTACT_TURNSTILE_SECRET_KEY", "test-secret", "--Turnstile:AllowedHostnames:0", "scpp.nl"],
            builder => {
                builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> {
                    ["ContactEmail:FoundationFrom"] = "noreply@blokhutdewildert.nl",
                    ["ContactEmail:AssociationFrom"] = "noreply@scpp.nl",
                    ["ContactEmail:FoundationTo"] = "bestuur@blokhutdewildert.nl",
                    ["ContactEmail:AssociationTo"] = "info@scpp.nl",
                    ["CONTACT_GMAIL_OAUTH_JSON"] = "{\"client_id\":\"test\",\"client_secret\":\"test\",\"refresh_token\":\"test\"}"
                });
                builder.Services.AddHttpClient(GmailClients.OAuth).ConfigurePrimaryHttpMessageHandler(() => gmail);
                builder.Services.AddHttpClient(GmailClients.Send).ConfigurePrimaryHttpMessageHandler(() => gmail);
                builder.Services.AddSingleton<ILogEventSink>(logs);
                builder.Services.AddHttpClient<TurnstileVerifier>().ConfigurePrimaryHttpMessageHandler(() => siteverify);
            });
        await app.StartAsync();
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!;
        client = new HttpClient { BaseAddress = new Uri(addresses.Addresses.Single()) };
    }

    [TestCleanup]
    public async Task Stop()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    [TestMethod]
    [DataRow("association")]
    [DataRow("foundation")]
    public async Task AcceptsBothFormsAndLogsEveryNormalizedFieldOnce(string source)
    {
        var response = await client.PostAsJsonAsync("/contact", Valid(source));
        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var envelope = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual(JsonValueKind.Null, envelope.RootElement.GetProperty("data").ValueKind);
        Assert.AreEqual(JsonValueKind.Null, envelope.RootElement.GetProperty("error").ValueKind);
        using var sent = JsonDocument.Parse(gmail.Requests.Last().Body);
        var raw = sent.RootElement.GetProperty("raw").GetString()!.Replace('-', '+').Replace('_', '/');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(raw.PadRight((raw.Length + 3) / 4 * 4, '=')));
        var recipient = source == "foundation" ? "bestuur@blokhutdewildert.nl" : "info@scpp.nl";
        var sender = source == "foundation" ? "noreply@blokhutdewildert.nl" : "noreply@scpp.nl";
        StringAssert.Contains(mime, $"From: {sender}\r\nTo: {recipient}\r\nReply-To: jan@example.nl\r\n");
        var logEvent = logs.Entries.Single();
        Assert.AreEqual(
            "Contact request received at {Timestamp} ({TraceId}): {Source}, {Name}, {Email}, {Message}, {ChildName}, {Phone}, {Subject}",
            logEvent.MessageTemplate.Text);
        var entry = logEvent.Properties.ToDictionary(property => property.Key,
            property => ((ScalarValue)property.Value).Value);
        Assert.AreEqual(source, entry["Source"]);
        Assert.AreEqual("Jan Jansen", entry["Name"]);
        Assert.AreEqual("jan@example.nl", entry["Email"]);
        Assert.AreEqual("Hello\nworld", entry["Message"]);
        Assert.AreEqual(source == "association" ? "Piet" : null, entry["ChildName"]);
        Assert.AreEqual(source == "foundation" ? "0164 123456" : null, entry["Phone"]);
        Assert.AreEqual(source == "foundation" ? "question" : null, entry["Subject"]);
        Assert.IsInstanceOfType<DateTimeOffset>(entry["Timestamp"]);
        Assert.AreEqual(TimeSpan.Zero, ((DateTimeOffset)entry["Timestamp"]!).Offset);
        var traceId = envelope.RootElement.GetProperty("trace").GetProperty("traceId").GetString();
        Assert.AreEqual(32, traceId!.Length);
        Assert.AreEqual(traceId, entry["TraceId"]);
        Assert.AreEqual(traceId, response.Headers.GetValues("X-Trace-Id").Single());
    }

    [TestMethod]
    public async Task ErrorResponsesToACorsRequestExposeTheTraceId()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/contact") { Content = JsonContent.Create(Valid() with { Name = "" }) };
        request.Headers.Add("Origin", "http://localhost:4173");

        using var response = await client.SendAsync(request);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("http://localhost:4173", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.AreEqual("X-Trace-Id", response.Headers.GetValues("Access-Control-Expose-Headers").Single());
        Assert.AreEqual(32, response.Headers.GetValues("X-Trace-Id").Single().Length);
    }

    [TestMethod]
    public async Task UnknownRoutesAndWrongMethodsAnswerInTheEnvelope()
    {
        using var notFound = await client.GetAsync("/nowhere");
        using var wrongMethod = await client.GetAsync("/contact");

        Assert.AreEqual(HttpStatusCode.NotFound, notFound.StatusCode);
        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
        using var body = JsonDocument.Parse(await wrongMethod.Content.ReadAsStringAsync());
        Assert.AreEqual("method-not-allowed", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual(0, siteverify.Calls);
    }

    [TestMethod]
    public async Task TheTraceOfAnIncomingRequestIsTheTraceOfTheResponseAndTheReceiptLog()
    {
        const string traceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        using var plain = new HttpClient(new SocketsHttpHandler { ActivityHeadersPropagator = null }) { BaseAddress = client.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/contact") { Content = JsonContent.Create(Valid()) };
        request.Headers.Add("traceparent", $"00-{traceId}-00f067aa0ba902b7-01");

        using var response = await plain.SendAsync(request);

        Assert.AreEqual(traceId, response.Headers.GetValues("X-Trace-Id").Single());
        Assert.AreEqual(traceId, ((ScalarValue)logs.Entries.Single().Properties["TraceId"]).Value);
    }

    [TestMethod]
    public async Task RemovedApiPrefixedRouteDoesNotProcessSubmissions()
    {
        var response = await client.PostAsJsonAsync("/api/contact", Valid());
        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual(0, siteverify.Calls);
        Assert.AreEqual(0, logs.Entries.Count);
        Assert.AreEqual(0, gmail.Requests.Count);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" \t\n ")]
    public async Task RejectsMissingAndWhitespaceRequiredFields(string? value)
    {
        var response = await client.PostAsJsonAsync("/contact", Valid() with { Name = value, Email = value, Message = value });
        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("validation-failed", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        var errors = body.RootElement.GetProperty("error").GetProperty("fields");
        foreach (var key in new[] { "name", "email", "message" }) {
            Assert.IsTrue(errors.TryGetProperty(key, out _));
        }

        Assert.AreEqual(0, logs.Entries.Count);
        Assert.AreEqual(0, gmail.Requests.Count);
    }

    [TestMethod]
    public async Task RejectsInvalidEmailSourceAndSubjectWithoutLogging()
    {
        foreach (var request in new[] {
            Valid() with { Email = "invalid" }, Valid() with { Email = "invalid address@example.nl" }, Valid() with { Source = "other" },
            Valid() with { Source = null }, Valid() with { Subject = "bad" },
            Valid() with { Subject = null }, Valid("association") with { Subject = "question" }
        }) {
            Assert.AreEqual(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/contact", request)).StatusCode);
        }

        Assert.AreEqual(0, logs.Entries.Count);
        Assert.AreEqual(0, gmail.Requests.Count);
    }

    [TestMethod]
    [DataRow("question")]
    [DataRow("viewing")]
    [DataRow("other")]
    public async Task AcceptsAllFoundationSubjects(string subject) =>
        Assert.AreEqual(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/contact", Valid() with { Subject = subject })).StatusCode);

    [TestMethod]
    [DataRow("{", "application/json", HttpStatusCode.BadRequest)]
    [DataRow("null", "application/json", HttpStatusCode.BadRequest)]
    [DataRow("{\"name\":123}", "application/json", HttpStatusCode.BadRequest)]
    [DataRow("hello", "text/plain", HttpStatusCode.UnsupportedMediaType)]
    public async Task RejectsMalformedBodies(string body, string type, HttpStatusCode status)
    {
        var response = await client.PostAsync("/contact", new StringContent(body, Encoding.UTF8, type));
        Assert.AreEqual(status, response.StatusCode);
        Assert.AreEqual(0, logs.Entries.Count);
        Assert.AreEqual(0, gmail.Requests.Count);
    }

    [TestMethod]
    public async Task OnlyAllowsConfiguredCorsOrigin()
    {
        foreach (var origin in new[] { "http://localhost:4173", "https://untrusted.example" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/contact");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "POST");
            request.Headers.Add("Access-Control-Request-Headers", "content-type");
            var response = await client.SendAsync(request);
            Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
            Assert.AreEqual(origin == "http://localhost:4173", response.Headers.Contains("Access-Control-Allow-Origin"));
            Assert.IsFalse(response.Headers.Contains("Access-Control-Allow-Credentials"));
        }
    }

    [TestMethod]
    public async Task RequiresVerificationBeforeReceipt()
    {
        foreach (var token in new[] { null, "", "  ", new string('x', 2049) })
        {
            var response = await client.PostAsJsonAsync("/contact", Valid() with { TurnstileToken = token });
            Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
            StringAssert.Contains(await response.Content.ReadAsStringAsync(), "turnstileToken");
        }
        Assert.AreEqual(0, siteverify.Calls);
        Assert.AreEqual(0, logs.Entries.Count);
        Assert.AreEqual(0, gmail.Requests.Count);
    }

    [TestMethod]
    public async Task SendsOnlySecretAndTokenToCanonicalSiteverify()
    {
        Assert.AreEqual(HttpStatusCode.OK, (await client.PostAsJsonAsync("/contact", Valid())).StatusCode);
        Assert.AreEqual("https://challenges.cloudflare.com/turnstile/v0/siteverify", siteverify.Url);
        Assert.AreEqual("secret=test-secret&response=test-token", siteverify.Body);
        Assert.IsFalse(logs.Entries.Single().Properties.ContainsKey("TurnstileToken"));
    }

    [TestMethod]
    public async Task AcceptsMaximumTokenLength()
    {
        Assert.AreEqual(HttpStatusCode.OK,
            (await client.PostAsJsonAsync("/contact", Valid() with { TurnstileToken = new string('x', 2048) })).StatusCode);
        Assert.AreEqual(1, siteverify.Calls);
    }

    [TestMethod]
    [DataRow("{\"success\":false,\"error-codes\":[\"timeout-or-duplicate\"]}")]
    [DataRow("{\"success\":true,\"hostname\":\"evil.example\",\"action\":\"contact\"}")]
    [DataRow("{\"success\":true,\"hostname\":\"scpp.nl\",\"action\":\"login\"}")]
    [DataRow("{\"success\":true}")]
    public async Task RejectsFailedExpiredDuplicateAndMismatchedVerification(string body)
    {
        siteverify.Response = body;
        var response = await client.PostAsJsonAsync("/contact", Valid());
        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual("verification-failed", problem.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual(0, logs.Entries.Count);
        Assert.AreEqual(0, gmail.Requests.Count);
    }

    [TestMethod]
    [DataRow("null", 200)]
    [DataRow("{}", 200)]
    [DataRow("{\"success\":null}", 200)]
    [DataRow("not json", 200)]
    [DataRow("{}", 500)]
    public async Task ProviderFailuresAreUnavailableWithoutReceipt(string body, int status)
    {
        siteverify.Response = body;
        siteverify.Status = (HttpStatusCode)status;
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, (await client.PostAsJsonAsync("/contact", Valid())).StatusCode);
        Assert.AreEqual(0, logs.Entries.Count);
        Assert.AreEqual(0, gmail.Requests.Count);
    }

    [TestMethod]
    public async Task GmailFailureReturnsUnavailableWithoutReceiptOrRetry()
    {
        gmail.GmailStatus = HttpStatusCode.Forbidden;
        gmail.GmailResponse = "private-provider-body";
        var response = await client.PostAsJsonAsync("/contact", Valid());
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        Assert.IsFalse(text.Contains("private-provider-body"));
        Assert.AreEqual("unavailable", JsonDocument.Parse(text).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual(0, logs.Entries.Count);
        Assert.AreEqual(2, gmail.Requests.Count);
    }

    [TestMethod]
    public async Task ReceiptIsRecordedAfterSendEvenWhenVisitorDisconnects()
    {
        using var cancellation = new CancellationTokenSource();
        gmail.Respond = (request, token) => {
            if (request.RequestUri!.Host == "oauth2.googleapis.com") {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(gmail.OAuthResponse) });
            }

            cancellation.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(gmail.GmailResponse) });
        };
        using var scope = app.Services.CreateScope();
        var sink = scope.ServiceProvider.GetRequiredService<Scpp.Shared.Contact.Api.Interfaces.IContactSubmissionSink>();
        var submission = Scpp.Shared.Contact.Api.Validation.ContactRequestValidator.Validate(Valid()).Submission!;
        Assert.IsTrue(await sink.SubmitAsync(submission, "trace", cancellation.Token));
        Assert.AreEqual(1, logs.Entries.Count);
    }

    [TestMethod]
    public async Task ValidationErrorsDoNotRedeemTokens()
    {
        Assert.AreEqual(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/contact", Valid() with { Name = null })).StatusCode);
        Assert.AreEqual(0, siteverify.Calls);
    }
}

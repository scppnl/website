using System.Net;
using System.Text.Json;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.UnitTests.Testing;
using Serilog.Events;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>
/// A call to Bold that is not successful is logged with the request that was sent and what Bold answered, so a refusal explains
/// itself. Never a header (so never the key), and never the body of a success, which can hold names or a key that opens a door.
/// </summary>
[TestClass]
public sealed class BoldFailureLoggingTests
{
    private const string Id = AccessRequests.Id;
    private const string Approve = """{"outcome":"approved","comment":"Akkoord."}""";
    private const string Reject = """{"outcome":"rejected","comment":"Helaas."}""";
    private const string UnsuccessfulCall = "Bold call was not successful";

    /// <summary>A summer morning far ahead, so the request is never over.</summary>
    private static readonly DateTimeOffset Start = new(2030, 7, 10, 7, 0, 0, TimeSpan.Zero);

    private static async Task<AccessTestHost> HostWithPendingRequestAsync()
    {
        var host = await AccessTestHost.StartAsync();
        host.Cloud.Seed(AccessRequests.Pending(start: Start));
        return host;
    }

    private static Task<HttpResponseMessage> DecideAsync(AccessTestHost host, string json) =>
        host.SendWithTokenAsync(HttpMethod.Put, $"/access/requests/{Id}/decision", TestTokens.Karin(), json);

    private static Task<HttpResponseMessage> SyncAsync(AccessTestHost host) =>
        host.SendWithTokenAsync(HttpMethod.Put, $"/access/requests/{Id}/lock-access", TestTokens.Karin());

    /// <summary>The log entries about unsuccessful calls to Bold, in order.</summary>
    private static List<LogEvent> Unsuccessful(AccessTestHost host) =>
        [.. host.Sink.Events.Where(logEvent => logEvent.MessageTemplate.Text.StartsWith(UnsuccessfulCall, StringComparison.Ordinal))];

    private static string Text(LogEvent logEvent, string property) => (string)((ScalarValue)logEvent.Properties[property]).Value!;

    private static int? Status(LogEvent logEvent) => ((ScalarValue)logEvent.Properties["BoldStatus"]).Value as int?;

    [TestMethod]
    public async Task ARefusedShareLogsTheRequestThatWasSentAndBoldsAnswer()
    {
        await using var host = await HostWithPendingRequestAsync();
        const string answer = """{"message":"Invalid input","code":"invalidInputErrorError","errorMessage":"Invalid input","errorCode":"invalidInputErrorError"}""";
        host.Bold.FailCreate(HttpStatusCode.BadRequest, answer);
        host.Bold.FailCreate(HttpStatusCode.BadRequest, answer);

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        var failed = Unsuccessful(host);
        Assert.HasCount(2, failed, "one line per lock that was refused");
        foreach (var logEvent in failed) {
            Assert.AreEqual(LogEventLevel.Warning, logEvent.Level);
            Assert.AreEqual("POST", Text(logEvent, "BoldMethod"));
            Assert.AreEqual("https://api.boldsmartlock.com/v2/shares", Text(logEvent, "BoldUrl"));
            Assert.AreEqual("provider-error", Text(logEvent, "FailureCategory"));
            Assert.AreEqual(400, Status(logEvent));
            Assert.AreEqual(answer, Text(logEvent, "BoldResponseJson"));

            // The request as it was sent, which is what to compare with Bold's reference.
            using var sent = JsonDocument.Parse(Text(logEvent, "BoldRequestJson"));
            var body = sent.RootElement;
            Assert.AreEqual(142540, body.GetProperty("organizationId").GetInt64());
            Assert.AreEqual(5001, body.GetProperty("receiver").GetProperty("userId").GetInt64());
            Assert.IsTrue(body.GetProperty("externalId").GetString()!.StartsWith($"scpp-access:{Id}:", StringComparison.Ordinal));
            Assert.IsFalse(body.GetProperty("personalSettings").GetProperty("notifications").GetBoolean());
        }
    }

    [TestMethod]
    public async Task AnAnswerThatIsNotJsonIsLoggedAsItWas()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError);

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("private provider body", Text(Unsuccessful(host).Single(), "BoldResponseJson"));
    }

    [TestMethod]
    public async Task AnAnswerOverSeveralLinesIsLoggedOnOneLine()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreate(HttpStatusCode.BadRequest, "{\r\n  \"message\": \"Invalid input\",\r\n\t\"errorCode\": \"invalidInputErrorError\"\r\n}\r\n");

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.AreEqual("""{   "message": "Invalid input", "errorCode": "invalidInputErrorError" }""", Text(Unsuccessful(host).Single(), "BoldResponseJson"));
    }

    [TestMethod]
    public async Task AnAnswerThatIsTooLongIsCutAndSaysHowLongItWas()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreate(HttpStatusCode.BadRequest, new string('x', 5000));

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        var logged = Text(Unsuccessful(host).Single(), "BoldResponseJson");
        Assert.AreEqual(new string('x', BoldLogText.MaxLength) + "...(truncated, 5000 characters)", logged);
    }

    [TestMethod]
    public async Task AFailedLookupLogsTheAddressAsSentAndHasNoRequestBody()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Bold.Down = HttpStatusCode.ServiceUnavailable;

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Create(new TokenSpec { Email = "nieuw.lid@scpp.nl" }));

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var failed = Unsuccessful(host).Single();
        Assert.AreEqual("GET", Text(failed, "BoldMethod"));
        StringAssert.Contains(Text(failed, "BoldUrl"), "/v2/users?organizationId=142540&search=nieuw.lid%40scpp.nl");
        Assert.AreEqual("(none)", Text(failed, "BoldRequestJson"));
        Assert.AreEqual(503, Status(failed));
    }

    [TestMethod]
    public async Task ACallWithoutAnAnswerLogsTheRequestAndSaysThereWasNoResponse()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Bold.Unreachable = true;

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Create(new TokenSpec { Email = "nieuw.lid@scpp.nl" }));

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        var failed = Unsuccessful(host).Single();
        Assert.AreEqual("network", Text(failed, "FailureCategory"));
        Assert.IsNull(Status(failed));
        Assert.AreEqual("(no response)", Text(failed, "BoldResponseJson"));
        StringAssert.Contains(Text(failed, "BoldUrl"), "/v2/users?");
    }

    [TestMethod]
    public async Task ASuccessStatusWithAnUnusableAnswerIsLoggedWithoutItsBody()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreate(HttpStatusCode.OK, """{"shareId":0,"webKey":"SECRET-WEB-KEY"}""");

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.BadGateway, response.StatusCode);
        var failed = Unsuccessful(host).Single();
        Assert.AreEqual("invalid-response", Text(failed, "FailureCategory"));
        Assert.AreEqual(200, Status(failed));
        Assert.AreEqual("(not logged: success status)", Text(failed, "BoldResponseJson"));
        Assert.DoesNotContain("SECRET-WEB-KEY", host.LogText());
    }

    [TestMethod]
    public async Task NoHeaderAndNoKeyIsEverLogged()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.FailCreates(HttpStatusCode.InternalServerError);
        host.Bold.Down = HttpStatusCode.Unauthorized;
        using var first = await DecideAsync(host, Approve);

        var log = host.LogText();

        Assert.IsNotEmpty(Unsuccessful(host));
        var basic = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{BoldStub.KeyId}:{BoldStub.Secret}"));
        foreach (var secret in new[] { BoldStub.KeyId, BoldStub.Secret, basic, "Authorization", "Basic " }) {
            Assert.DoesNotContain(secret, log);
        }
    }

    [TestMethod]
    public async Task AShareThatExistsAlreadyIsLoggedAsInformationNotAsAFailure()
    {
        await using var host = await HostWithPendingRequestAsync();
        host.Bold.LoseCreateAnswers(1);
        using var first = await DecideAsync(host, Approve);
        host.Bold.ListsOmitExternalIds = true;

        using var retried = await SyncAsync(host);

        var duplicate = Unsuccessful(host).Single(logEvent => Text(logEvent, "FailureCategory") == "duplicate");
        Assert.AreEqual(LogEventLevel.Information, duplicate.Level);
        Assert.AreEqual(409, Status(duplicate));
        StringAssert.Contains(Text(duplicate, "BoldResponseJson"), "DuplicateShareExternalId");
    }

    [TestMethod]
    public async Task AShareThatIsGoneAlreadyIsLoggedAsInformationNotAsAFailure()
    {
        await using var host = await HostWithPendingRequestAsync();
        using var approved = await DecideAsync(host, Approve);
        foreach (var share in host.Bold.Shares) {
            host.Bold.RemoveShare(share.Id);
        }

        using var rejected = await DecideAsync(host, Reject);

        Assert.AreEqual(HttpStatusCode.OK, rejected.StatusCode);
        var gone = Unsuccessful(host).Where(logEvent => Text(logEvent, "FailureCategory") == "already-gone").ToList();
        Assert.HasCount(2, gone);
        Assert.IsTrue(gone.All(logEvent => logEvent.Level == LogEventLevel.Information && Text(logEvent, "BoldMethod") == "DELETE" && Status(logEvent) == 404));
    }

    [TestMethod]
    public async Task ASuccessfulApprovalLogsNoUnsuccessfulCall()
    {
        await using var host = await HostWithPendingRequestAsync();

        using var response = await DecideAsync(host, Approve);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.IsEmpty(Unsuccessful(host));
    }
}

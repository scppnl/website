using System.Net;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>
/// <c>POST /access/requests</c> and Bold: a requester Bold does not know is told so before anything is stored (read-only, with the
/// signed-in user's own address), while Bold being unreachable never stops a request that can be stored.
/// </summary>
[TestClass]
public sealed class SubmitAccessRequestBoldTests
{
    private const string Stranger = "nieuw.lid@scpp.nl";

    private static Task<HttpResponseMessage> SubmitAsync(AccessTestHost host, string email) =>
        host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Create(new TokenSpec { Email = email }));

    [TestMethod]
    public async Task ARequesterBoldDoesNotKnowIsRefusedAndNothingIsStoredOrMailed()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await SubmitAsync(host, Stranger);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        Assert.AreEqual("bold-user-not-found", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.AreEqual(0, host.Cloud.Writes, "nothing is stored");
        Assert.IsEmpty(host.Gmail.Mail, "the board is not mailed");
    }

    [TestMethod]
    public async Task OnlyTheSignedInUsersAddressIsLookedUpAndNothingIsChangedInBold()
    {
        await using var host = await AccessTestHost.StartAsync();
        var body = AccessTestHost.SubmitJson(DateTimeOffset.UtcNow.AddDays(7), TimeSpan.FromHours(2))[..^1] +
            ""","email":"someone.else@scpp.nl","requester":{"email":"someone.else@scpp.nl"}}""";

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Create(new TokenSpec { Email = Stranger }), body);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        var call = host.Bold.Calls.Single();
        Assert.AreEqual("GET", call.Method);
        Assert.AreEqual("/v2/users", call.Path);
        Assert.Contains(Uri.EscapeDataString(Stranger), call.Query);
        Assert.DoesNotContain("someone.else", call.Query);
        Assert.IsEmpty(host.Bold.ForbiddenCalls);
    }

    [TestMethod]
    public async Task ARequesterBoldKnowsIsStoredWithoutTouchingTheirAccess()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await SubmitAsync(host, "Mila@SCPP.nl");

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(1, host.Cloud.Writes);
        Assert.IsTrue(host.Bold.Calls.All(call => call is { Method: "GET", Path: "/v2/users" }), "submitting only looks the user up");
        Assert.IsEmpty(host.Bold.Shares, "nothing goes into Bold before a manager approves");
        Assert.IsEmpty(host.Bold.ForbiddenCalls);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.ServiceUnavailable)]
    [DataRow(HttpStatusCode.Unauthorized)]
    public async Task WhenBoldCannotBeAskedTheRequestIsStillStoredAndTheBoardMailed(HttpStatusCode boldStatus)
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Bold.Down = boldStatus;

        using var response = await SubmitAsync(host, Stranger);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual(1, host.Cloud.Writes);
        Assert.HasCount(1, host.Gmail.Mail);
        var log = host.LogText();
        Assert.Contains("let through", log);
        // The failed lookup is logged as it was sent, with Bold's answer, and without a header or the key.
        Assert.Contains("Bold call was not successful", log);
        Assert.Contains("BoldUrl=\"https://api.boldsmartlock.com/v2/users?organizationId=142540&search=nieuw.lid%40scpp.nl", log);
        Assert.Contains($"BoldStatus={(int)boldStatus}", log);
        Assert.DoesNotContain(BoldStub.Secret, log);
        Assert.DoesNotContain("Authorization", log);
    }

    [TestMethod]
    public async Task AnAnswerFromBoldThatCannotBeUsedDoesNotStopTheRequestEither()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Bold.ListsHoldNull = true;

        using var response = await SubmitAsync(host, Stranger);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode, "a list with a null entry is Bold being unusable, not a crash");
        Assert.AreEqual(1, host.Cloud.Writes);
        var log = host.LogText();
        Assert.Contains("let through", log);
        // A success status is logged, but never its body, which for a list of users holds names and phone numbers.
        Assert.Contains("invalid-response", log);
        Assert.Contains("BoldResponseJson=\"(not logged: success status)\"", log);
        Assert.DoesNotContain(BoldStub.Secret, log);
    }

    [TestMethod]
    public async Task WhenBoldCannotBeAskedAndTheRequestCannotBeStoredTheAnswerIsServiceUnavailable()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Bold.Down = HttpStatusCode.ServiceUnavailable;
        host.Cloud.FirestoreAnswers(HttpStatusCode.InternalServerError);

        using var response = await SubmitAsync(host, Stranger);

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.AreEqual("unavailable", (await ApiBody.ErrorAsync(response)).GetProperty("code").GetString());
        Assert.IsEmpty(host.Gmail.Mail);
    }

    [TestMethod]
    public async Task SeveralUsersWithTheAddressDoNotStopTheRequest()
    {
        await using var host = await AccessTestHost.StartAsync();
        host.Bold.AddUser("mila@scpp.nl", 5201);

        using var response = await SubmitAsync(host, "mila@scpp.nl");

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode, "a manager's check decides what to do with a doubled account");
        Assert.AreEqual(1, host.Cloud.Writes);
    }

    [TestMethod]
    public async Task AnInvalidRequestIsRefusedBeforeBoldIsAsked()
    {
        await using var host = await AccessTestHost.StartAsync();
        var invalid = AccessTestHost.SubmitJson(DateTimeOffset.UtcNow.AddDays(-1), TimeSpan.FromHours(2), "kort");

        using var response = await host.SendWithTokenAsync(HttpMethod.Post, "/access/requests", TestTokens.Create(new TokenSpec { Email = Stranger }), invalid);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.IsEmpty(host.Bold.Calls);
    }

    [TestMethod]
    public async Task TheRefusalLogsNoAddress()
    {
        await using var host = await AccessTestHost.StartAsync();

        using var response = await SubmitAsync(host, Stranger);

        Assert.AreEqual(HttpStatusCode.Conflict, response.StatusCode);
        var log = host.LogText();
        Assert.Contains("no user", log);
        Assert.DoesNotContain(Stranger, log);
        Assert.DoesNotContain(BoldStub.Secret, log);
    }
}

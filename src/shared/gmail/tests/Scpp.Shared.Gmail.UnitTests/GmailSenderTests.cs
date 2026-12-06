using System.Net;
using System.Text.Json;
using Scpp.Shared.Gmail.UnitTests.Testing;

namespace Scpp.Shared.Gmail.UnitTests;

[TestClass]
public sealed class GmailSenderTests
{
    private static async Task<GmailSendResult> SendAsync(GmailHttpStub stub, CancellationToken cancellationToken = default)
    {
        using var tokens = new GmailTokenProvider(stub, Credentials.Sample(), new TestClock());
        using var client = stub.CreateClient("");
        return await new GmailSender(client, tokens).SendAsync("raw-message", cancellationToken);
    }

    [TestMethod]
    public async Task AcceptedMessageGoesToGmailWithTheBearerToken()
    {
        using var stub = new GmailHttpStub();
        var result = await SendAsync(stub);
        Assert.IsTrue(result.Accepted);
        Assert.AreEqual("gmail-message", result.MessageId);
        Assert.IsNull(result.FailureCategory);
        var requests = stub.Requests.ToArray();
        Assert.HasCount(2, requests);
        Assert.AreEqual("https://gmail.googleapis.com/gmail/v1/users/me/messages/send", requests[1].Url);
        Assert.AreEqual("Bearer access", requests[1].Authorization);
        using var json = JsonDocument.Parse(requests[1].Body);
        Assert.AreEqual("raw-message", json.RootElement.GetProperty("raw").GetString());
    }

    [TestMethod]
    [DataRow(true, 400, "oauth-rejected")]
    [DataRow(true, 401, "oauth-rejected")]
    [DataRow(false, 401, "gmail-unauthorized")]
    [DataRow(false, 403, "gmail-rejected")]
    [DataRow(false, 429, "gmail-rejected")]
    [DataRow(false, 500, "gmail-rejected")]
    public async Task ProviderErrorsFailWithoutRetryAndWithACategory(bool oauth, int status, string category)
    {
        using var stub = new GmailHttpStub();
        if (oauth) {
            stub.OAuthStatus = (HttpStatusCode)status;
        } else {
            stub.GmailStatus = (HttpStatusCode)status;
        }

        var result = await SendAsync(stub);
        Assert.IsFalse(result.Accepted);
        Assert.IsNull(result.MessageId);
        Assert.AreEqual(category, result.FailureCategory);
        Assert.AreEqual(oauth || status < 500, result.SafeToRetry);
        Assert.AreEqual(oauth ? 1 : 2, stub.Requests.Count);
    }

    [TestMethod]
    [DataRow(true, "not-json", "invalid-response")]
    [DataRow(true, "null", "oauth-invalid-response")]
    [DataRow(true, "{}", "oauth-invalid-response")]
    [DataRow(true, "{\"access_token\":\"a\",\"expires_in\":1,\"token_type\":\"Bearer\"}", "oauth-invalid-response")]
    [DataRow(false, "not-json", "invalid-response")]
    [DataRow(false, "null", "gmail-invalid-response")]
    [DataRow(false, "{}", "gmail-invalid-response")]
    public async Task MalformedResponsesFailClosed(bool oauth, string response, string category)
    {
        using var stub = new GmailHttpStub();
        if (oauth) {
            stub.OAuthResponse = response;
        } else {
            stub.GmailResponse = response;
        }

        var result = await SendAsync(stub);
        Assert.IsFalse(result.Accepted);
        Assert.AreEqual(category, result.FailureCategory);
        Assert.AreEqual(oauth, result.SafeToRetry);
    }

    [TestMethod]
    public async Task NetworkErrorsAndProviderTimeoutsFailWithoutExposingTheirMessage()
    {
        using var stub = new GmailHttpStub();
        stub.Respond = (_, _) => throw new HttpRequestException("must not be exposed");
        var network = await SendAsync(stub);
        Assert.AreEqual("network", network.FailureCategory);
        stub.Respond = (_, _) => throw new TaskCanceledException("provider timeout");
        var timeout = await SendAsync(stub);
        Assert.AreEqual("timeout", timeout.FailureCategory);
    }

    [TestMethod]
    public async Task CancellationByTheCallerPropagates()
    {
        using var stub = new GmailHttpStub();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stub.Respond = async (_, token) => {
            entered.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new(HttpStatusCode.OK);
        };
        using var cancellation = new CancellationTokenSource();
        // The token request waits for the stub, which waits for the caller to give up.
        var sending = SendAsync(stub, cancellation.Token);
        await entered.Task;
        cancellation.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => sending);
    }

    [TestMethod]
    public async Task ACallerThatGoesAwayAfterSendingStartedStillGetsTheResult()
    {
        using var stub = new GmailHttpStub();
        var sendingStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        stub.Respond = async (request, _) => {
            if (request.RequestUri!.Host == "oauth2.googleapis.com") {
                return new(HttpStatusCode.OK) { Content = new StringContent(stub.OAuthResponse) };
            }

            sendingStarted.SetResult();
            await release.Task;
            return new(HttpStatusCode.OK) { Content = new StringContent(stub.GmailResponse) };
        };
        using var cancellation = new CancellationTokenSource();
        var sending = SendAsync(stub, cancellation.Token);
        await sendingStarted.Task;
        await cancellation.CancelAsync();
        release.SetResult();
        var result = await sending;
        Assert.IsTrue(result.Accepted, "The message was sent, so it must be reported as sent.");
    }

    [TestMethod]
    public async Task UnauthorizedSendInvalidatesTheTokenWithoutRetryingTheMessage()
    {
        using var stub = new GmailHttpStub { GmailStatus = HttpStatusCode.Unauthorized };
        using var tokens = new GmailTokenProvider(stub, Credentials.Sample(), new TestClock());
        using var client = stub.CreateClient("");
        var sender = new GmailSender(client, tokens);
        Assert.AreEqual("gmail-unauthorized", (await sender.SendAsync("raw", CancellationToken.None)).FailureCategory);
        Assert.HasCount(2, stub.Requests);

        stub.GmailStatus = HttpStatusCode.OK;
        stub.OAuthResponse = "{\"access_token\":\"renewed\",\"expires_in\":3600,\"token_type\":\"Bearer\"}";
        Assert.IsTrue((await sender.SendAsync("raw", CancellationToken.None)).Accepted);
        var requests = stub.Requests.ToArray();
        Assert.HasCount(4, requests);
        Assert.AreEqual("https://oauth2.googleapis.com/token", requests[2].Url);
        Assert.AreEqual("Bearer renewed", requests[3].Authorization);
    }
}

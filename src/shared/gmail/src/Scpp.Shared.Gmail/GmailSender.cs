using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Scpp.Shared.Gmail;

/// <summary>
/// Sends one prepared message through the Gmail API as the authorized mailbox. It never retries and never logs: it returns what
/// happened, so each API logs in its own words. Authentication and sending share one deadline of 15 seconds.
/// </summary>
public sealed class GmailSender(HttpClient client, GmailTokenProvider tokens)
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(15);

    /// <param name="raw">The message as <see cref="GmailRawMessage.Create"/> makes it.</param>
    /// <param name="cancellationToken">
    /// Cancels the wait for the access token. Once sending has started it is finished anyway (within the deadline), so a caller
    /// that goes away cannot leave a message sent but unrecorded; a cancellation before that point is thrown.
    /// </param>
    public async Task<GmailSendResult> SendAsync(string raw, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(Deadline);
        using var acquisition = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        var sendStarted = false;
        try
        {
            var token = await tokens.GetTokenAsync(acquisition.Token);
            using var message = CreateMessage(raw, token);
            cancellationToken.ThrowIfCancellationRequested();
            sendStarted = true;
            using var response = await client.SendAsync(message, deadline.Token);
            return await ReadAsync(response, token, deadline.Token);
        }
        catch (Exception exception) when (exception is GmailDeliveryException or HttpRequestException or JsonException ||
            exception is OperationCanceledException && (sendStarted || !cancellationToken.IsCancellationRequested))
        {
            var category = exception switch {
                GmailDeliveryException failure => failure.Category,
                OperationCanceledException => "timeout", JsonException => "invalid-response", _ => "network"
            };
            return sendStarted ? GmailSendResult.Unconfirmed(category) : GmailSendResult.RetryableFailure(category);
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Major Code Smell", "S1075:URIs should not be hardcoded",
        Justification = "Gmail uses this fixed protocol endpoint for the authenticated user; it is not deployment configuration.")]
    private static HttpRequestMessage CreateMessage(string raw, string token)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "https://gmail.googleapis.com/gmail/v1/users/me/messages/send");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        message.Content = JsonContent.Create(new GmailSendRequest(raw), GmailJsonContext.Default.GmailSendRequest);
        return message;
    }

    private async Task<GmailSendResult> ReadAsync(HttpResponseMessage response, string token, CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized) {
            await tokens.InvalidateAsync(token, cancellationToken);
            return GmailSendResult.RetryableFailure("gmail-unauthorized");
        }

        if (!response.IsSuccessStatusCode) {
            var status = (int)response.StatusCode;
            return status is >= 400 and < 500 && response.StatusCode != HttpStatusCode.RequestTimeout
                ? GmailSendResult.RetryableFailure("gmail-rejected")
                : GmailSendResult.Unconfirmed("gmail-rejected");
        }

        var result = await response.Content.ReadFromJsonAsync(GmailJsonContext.Default.GmailSendResponse, cancellationToken);
        if (string.IsNullOrWhiteSpace(result?.Id) || result.Id.Length > 256 || result.Id.Any(char.IsControl)) {
            throw new GmailDeliveryException("gmail-invalid-response");
        }

        return GmailSendResult.Success(result.Id);
    }
}

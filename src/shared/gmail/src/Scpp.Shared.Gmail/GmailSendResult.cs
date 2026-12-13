namespace Scpp.Shared.Gmail;

/// <summary>What became of one message: accepted by Gmail, or not, with a category that is safe to log.</summary>
public sealed record GmailSendResult
{
    /// <summary>True when Gmail accepted the message. That is not a promise that it reaches an inbox.</summary>
    public required bool Accepted { get; init; }

    /// <summary>True when the message was never sent to Gmail or Gmail explicitly rejected it.</summary>
    public bool SafeToRetry { get; init; }

    /// <summary>Gmail's id for the accepted message; null when it was not accepted.</summary>
    public string? MessageId { get; init; }

    /// <summary>
    /// Why it was not accepted: an application-defined value such as <c>oauth-rejected</c>, <c>oauth-rejected-invalid-grant</c>, <c>gmail-rejected</c>, <c>timeout</c> or
    /// <c>network</c>, never a provider response or exception message. Null when it was accepted.
    /// </summary>
    public string? FailureCategory { get; init; }

    internal static GmailSendResult Success(string messageId) => new() { Accepted = true, MessageId = messageId };

    internal static GmailSendResult RetryableFailure(string category) =>
        new() { Accepted = false, FailureCategory = category, SafeToRetry = true };

    internal static GmailSendResult Unconfirmed(string category) =>
        new() { Accepted = false, FailureCategory = category };
}

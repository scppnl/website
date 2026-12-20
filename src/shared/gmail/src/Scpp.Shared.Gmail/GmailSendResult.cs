namespace Scpp.Shared.Gmail;

public sealed record GmailSendResult
{
    /// <summary>Not a promise that the message reaches an inbox.</summary>
    public required bool Accepted { get; init; }

    public bool SafeToRetry { get; init; }

    public string? MessageId { get; init; }

    /// <summary>An application-defined value, never a provider response or exception message.</summary>
    public string? FailureCategory { get; init; }

    internal static GmailSendResult Success(string messageId) => new() { Accepted = true, MessageId = messageId };

    internal static GmailSendResult RetryableFailure(string category) =>
        new() { Accepted = false, FailureCategory = category, SafeToRetry = true };

    internal static GmailSendResult Unconfirmed(string category) =>
        new() { Accepted = false, FailureCategory = category };
}

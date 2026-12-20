namespace Scpp.Shared.Gmail;

public sealed record GmailMessage
{
    public required string From { get; init; }

    public string? FromName { get; init; }

    public required string To { get; init; }

    public string? ReplyTo { get; init; }

    public required string Subject { get; init; }

    public required string Text { get; init; }
}

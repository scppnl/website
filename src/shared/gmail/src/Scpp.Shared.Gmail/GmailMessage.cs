namespace Scpp.Shared.Gmail;

/// <summary>A plain-text message to one recipient, before it is encoded for Gmail.</summary>
public sealed record GmailMessage
{
    /// <summary>The sending mailbox: the one the credentials belong to.</summary>
    public required string From { get; init; }

    /// <summary>
    /// The name mail programs show for the sender, in place of the address; null shows only the address. It must satisfy
    /// <see cref="MailboxName.IsValid"/>: 1 to 64 printable ASCII characters, so a name like <c>Renée</c> or an empty string is
    /// not allowed. <see cref="GmailRawMessage.Create"/> throws an <see cref="ArgumentException"/> for any other name, with the
    /// same message as for an invalid address, so pass a valid name or <c>null</c>.
    /// </summary>
    public string? FromName { get; init; }

    public required string To { get; init; }

    /// <summary>Where a reply goes; null when it can go to <see cref="From"/>.</summary>
    public string? ReplyTo { get; init; }

    public required string Subject { get; init; }

    public required string Text { get; init; }
}

using System.Globalization;
using System.Text;

namespace Scpp.Shared.Gmail;

/// <summary>Builds the <c>raw</c> value of Gmail's send call: a plain-text UTF-8 message, base64url encoded.</summary>
public static class GmailRawMessage
{
    /// <summary>
    /// The most bytes of subject in the first encoded word. RFC 2047 allows at most 76 characters on a line that holds an
    /// encoded word, and that line starts with the nine characters of <c>Subject: </c>: 39 bytes are 52 base64 characters,
    /// so the line is 9 + 12 + 52 = 73 characters long.
    /// </summary>
    private const int FirstSubjectBytes = 39;

    /// <summary>
    /// The most bytes of subject in each further encoded word, on a folded line that starts with one space: 45 bytes are
    /// 60 base64 characters, so the word is 72 characters (at most 75) and the line 73 (at most 76).
    /// </summary>
    private const int SubjectBytesPerWord = 45;

    /// <summary>
    /// Only validated single addresses enter a header; the subject and the text are encoded, so nothing in them can add a header.
    /// A subject that does not fit one encoded word continues on folded lines. The Message-ID takes the domain of
    /// <see cref="GmailMessage.From"/>, so it matches the sender. A sender name is written as <c>"Name" &lt;address&gt;</c>.
    /// </summary>
    /// <exception cref="ArgumentException">An address is not a single plain mailbox, or the sender name is not a plain name.</exception>
    public static string Create(GmailMessage message, DateTimeOffset now)
    {
        if (!MailboxAddress.IsValid(message.From) || !MailboxAddress.IsValid(message.To) ||
            message.ReplyTo is not null && !MailboxAddress.IsValid(message.ReplyTo) ||
            message.FromName is not null && !MailboxName.IsValid(message.FromName)) {
            throw new ArgumentException("Invalid mailbox.", nameof(message));
        }

        var from = message.FromName is null ? message.From : $"\"{message.FromName}\" <{message.From}>";
        var replyHeader = message.ReplyTo is null ? "" : $"Reply-To: {message.ReplyTo}\r\n";
        var body = Convert.ToBase64String(Encoding.UTF8.GetBytes(message.Text.ReplaceLineEndings("\r\n")), Base64FormattingOptions.InsertLineBreaks);
        var mime = $"From: {from}\r\nTo: {message.To}\r\n{replyHeader}" +
            $"Subject: {EncodeSubject(message.Subject)}\r\nDate: {now.UtcDateTime.ToString("r", CultureInfo.InvariantCulture)}\r\n" +
            $"Message-ID: <{Guid.NewGuid():N}@{message.From[(message.From.LastIndexOf('@') + 1)..]}>\r\nMIME-Version: 1.0\r\n" +
            $"Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n{body}\r\n";
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(mime)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static string EncodeSubject(string subject)
    {
        var words = new List<string>();
        var bytes = new List<byte>();
        Span<byte> buffer = stackalloc byte[4];
        foreach (var rune in subject.EnumerateRunes()) {
            var length = rune.EncodeToUtf8(buffer);
            if (bytes.Count + length > (words.Count == 0 ? FirstSubjectBytes : SubjectBytesPerWord)) {
                words.Add(Word(bytes));
                bytes.Clear();
            }

            bytes.AddRange(buffer[..length]);
        }

        if (bytes.Count > 0 || words.Count == 0) {
            words.Add(Word(bytes));
        }

        return string.Join("\r\n ", words);
    }

    private static string Word(List<byte> bytes) => $"=?utf-8?B?{Convert.ToBase64String([.. bytes])}?=";
}

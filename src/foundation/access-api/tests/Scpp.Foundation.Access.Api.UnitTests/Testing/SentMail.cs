using System.Text;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>A message as Gmail received it, decoded: what a recipient's mail program would show.</summary>
internal sealed record SentMail(string Headers, string Subject, string Body)
{
    internal string From => Header("From")!;

    internal string To => Header("To")!;

    internal string? ReplyTo => Header("Reply-To");

    internal string? Header(string name) =>
        Headers.Split("\r\n").FirstOrDefault(line => line.StartsWith(name + ": ", StringComparison.Ordinal))?[(name.Length + 2)..];

    /// <summary>Decodes the <c>raw</c> value of Gmail's send call.</summary>
    internal static SentMail Parse(string raw)
    {
        var padded = raw.Replace('-', '+').Replace('_', '/');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(padded.PadRight((padded.Length + 3) / 4 * 4, '=')));
        var parts = mime.Split("\r\n\r\n", 2);
        var lines = parts[0].Split("\r\n");
        var start = Array.FindIndex(lines, line => line.StartsWith("Subject: ", StringComparison.Ordinal));
        var words = new List<string> { lines[start]["Subject: ".Length..] };
        words.AddRange(lines[(start + 1)..].TakeWhile(line => line.StartsWith(' ')).Select(line => line.TrimStart()));
        var subject = string.Concat(words.Select(word => Encoding.UTF8.GetString(Convert.FromBase64String(word["=?utf-8?B?".Length..^"?=".Length]))));
        return new(parts[0], subject, Encoding.UTF8.GetString(Convert.FromBase64String(parts[1])));
    }
}

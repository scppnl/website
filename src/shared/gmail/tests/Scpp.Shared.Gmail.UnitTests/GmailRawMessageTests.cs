using System.Text;

namespace Scpp.Shared.Gmail.UnitTests;

[TestClass]
public sealed class GmailRawMessageTests
{
    private static readonly DateTimeOffset Now = new(2027, 6, 4, 12, 0, 0, TimeSpan.Zero);

    private static GmailMessage Message(string subject = "Onderwerp", string text = "Tekst", string? replyTo = "reply@example.org") => new()
    {
        From = "noreply@blokhutdewildert.nl", To = "to@example.org", ReplyTo = replyTo, Subject = subject, Text = text,
    };

    /// <summary>The message as Gmail will parse it: the headers and the decoded body.</summary>
    private static (string Headers, string Body) Decode(string raw)
    {
        var padded = raw.Replace('-', '+').Replace('_', '/');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(padded.PadRight((padded.Length + 3) / 4 * 4, '=')));
        var parts = mime.Split("\r\n\r\n", 2);
        return (parts[0], Encoding.UTF8.GetString(Convert.FromBase64String(parts[1])));
    }

    /// <summary>The physical lines of the Subject header: the <c>Subject: </c> line and the folded lines after it.</summary>
    private static string[] SubjectLines(string headers)
    {
        var lines = headers.Split("\r\n");
        var start = Array.FindIndex(lines, line => line.StartsWith("Subject: ", StringComparison.Ordinal));
        return [lines[start], .. lines[(start + 1)..].TakeWhile(line => line.StartsWith(' '))];
    }

    /// <summary>The subject after unfolding and decoding its encoded words.</summary>
    private static string Subject(string headers)
    {
        var lines = SubjectLines(headers);
        Assert.IsTrue(lines.All(line => line.Length <= 76), "A line that holds an encoded word is at most 76 characters.");
        var folded = new List<string> { lines[0]["Subject: ".Length..] };
        folded.AddRange(lines[1..].Select(line => line.TrimStart()));
        Assert.IsTrue(folded.All(word => word.Length <= 75), "An encoded word is at most 75 characters.");
        return string.Concat(folded.Select(word => Encoding.UTF8.GetString(Convert.FromBase64String(word["=?utf-8?B?".Length..^"?=".Length]))));
    }

    [TestMethod]
    public void BuildsTheHeadersAndAnEncodedBody()
    {
        var (headers, body) = Decode(GmailRawMessage.Create(Message("Nieuwe aanvraag – 05-06-2027", "Hé\nwereld"), Now));
        StringAssert.StartsWith(headers, "From: noreply@blokhutdewildert.nl\r\nTo: to@example.org\r\nReply-To: reply@example.org\r\nSubject: ");
        StringAssert.Contains(headers, "Date: Fri, 04 Jun 2027 12:00:00 GMT");
        StringAssert.Contains(headers, "MIME-Version: 1.0\r\nContent-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64");
        Assert.AreEqual("Nieuwe aanvraag – 05-06-2027", Subject(headers));
        Assert.AreEqual("Hé\r\nwereld", body);
    }

    [TestMethod]
    public void ASenderNameIsWrittenInFrontOfTheAddress()
    {
        var message = Message() with { FromName = "Blokhut De Wildert" };
        var (headers, _) = Decode(GmailRawMessage.Create(message, Now));
        StringAssert.StartsWith(headers, "From: \"Blokhut De Wildert\" <noreply@blokhutdewildert.nl>\r\nTo: to@example.org\r\n");
        Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(headers, @"Message-ID: <[0-9a-f]{32}@blokhutdewildert\.nl>"));
    }

    [TestMethod]
    public void WithoutASenderNameTheFromHeaderIsTheBareAddress()
    {
        var (headers, _) = Decode(GmailRawMessage.Create(Message(), Now));
        StringAssert.StartsWith(headers, "From: noreply@blokhutdewildert.nl\r\nTo: ");
    }

    [TestMethod]
    [DataRow("Blokhut\r\nBcc: victim@example.org")]
    [DataRow("Blokhut \"De\" Wildert")]
    [DataRow("Blokhut\\")]
    [DataRow("Blokhut Wildért")]
    [DataRow("")]
    public void UnsafeSenderNamesAreRefused(string name) =>
        Assert.Throws<ArgumentException>(() => GmailRawMessage.Create(Message() with { FromName = name }, Now));

    [TestMethod]
    public void WithoutAReplyAddressThereIsNoReplyHeader()
    {
        var (headers, _) = Decode(GmailRawMessage.Create(Message(replyTo: null), Now));
        Assert.IsFalse(headers.Contains("Reply-To", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheMessageIdTakesTheDomainOfTheSender()
    {
        var (headers, _) = Decode(GmailRawMessage.Create(Message(), Now));
        Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(headers, @"Message-ID: <[0-9a-f]{32}@blokhutdewildert\.nl>"));
    }

    [TestMethod]
    public void ALongSubjectContinuesOnFoldedLinesWithoutSplittingACharacter()
    {
        var subject = "Nieuwe toegangsaanvraag van " + string.Concat(Enumerable.Repeat("Zoë Ünal 😀 ", 12));
        var (headers, _) = Decode(GmailRawMessage.Create(Message(subject), Now));
        Assert.AreEqual(subject, Subject(headers));
        Assert.IsTrue(headers.Split("\r\n").Count(line => line.StartsWith(' ')) >= 2);
    }

    [TestMethod]
    [DataRow(39, 1)]
    [DataRow(40, 2)]
    [DataRow(45, 2)]
    [DataRow(84, 2)]
    [DataRow(85, 3)]
    public void EveryLineOfAnAsciiSubjectFitsTheLineLimit(int length, int lines)
    {
        var subject = new string('a', length);
        var (headers, _) = Decode(GmailRawMessage.Create(Message(subject), Now));
        Assert.AreEqual(subject, Subject(headers));
        Assert.HasCount(lines, SubjectLines(headers));
    }

    [TestMethod]
    public void AnEmptySubjectIsStillAHeader()
    {
        var (headers, _) = Decode(GmailRawMessage.Create(Message(subject: ""), Now));
        Assert.AreEqual("", Subject(headers));
    }

    [TestMethod]
    public void TextCannotAddHeaders()
    {
        var (headers, body) = Decode(GmailRawMessage.Create(Message("Hallo\r\nBcc: victim@example.org", "Hoi\r\nBcc: victim@example.org"), Now));
        Assert.IsFalse(headers.Contains("Bcc:", StringComparison.Ordinal));
        StringAssert.Contains(body, "Bcc: victim@example.org");
        Assert.AreEqual("Hallo\r\nBcc: victim@example.org", Subject(headers));
    }

    [TestMethod]
    [DataRow("a@example.org\r\nBcc: victim@example.org", "to@example.org", "reply@example.org")]
    [DataRow("noreply@blokhutdewildert.nl", "a@example.org,b@example.org", "reply@example.org")]
    [DataRow("noreply@blokhutdewildert.nl", "to@example.org", "Name<a@example.org>")]
    public void UnsafeAddressesAreRefused(string from, string to, string replyTo) =>
        Assert.Throws<ArgumentException>(() => GmailRawMessage.Create(
            new() { From = from, To = to, ReplyTo = replyTo, Subject = "s", Text = "t" }, Now));
}

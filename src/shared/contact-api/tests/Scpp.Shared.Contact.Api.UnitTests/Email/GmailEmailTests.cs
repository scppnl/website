using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Scpp.Shared.Contact.Api.Configuration;
using Scpp.Shared.Contact.Infrastructure.Email;
using Scpp.Shared.Contact.Domain.Models;
using Scpp.Shared.Gmail;

namespace Scpp.Shared.Contact.Api.UnitTests.Email;

[TestClass]
public sealed class GmailEmailTests
{
    private static ContactEmailSettings Settings() => new("noreply@blokhutdewildert.nl", "noreply@scpp.nl", "bestuur@blokhutdewildert.nl", "info@scpp.nl",
        new() { ClientId = "client+id", ClientSecret = "secret&", RefreshToken = "refresh/" });

    private static ContactSubmission Request(string source = "foundation") => new(
        source, "José Jansen", "renter@example.org", "Eén vraag:\nKunnen wij koffie zetten?\nBcc: nobody@example.org",
        source == "association" ? "Zoë" : null, source == "foundation" ? "0123456789" : null,
        source == "foundation" ? "viewing" : null);

    [TestMethod]
    public async Task ProviderExceptionDataNeverEntersLogs()
    {
        using var stub = new GmailHttpStub();
        stub.Respond = (_, _) => throw new HttpRequestException("secret-token and private message");
        var logs = new EmailLogRecorder();
        var settings = Settings();
        using var tokens = new GmailTokenProvider(stub, settings.Credentials, new EmailTestClock());
        using var client = stub.CreateClient("");
        var sender = new GmailContactEmailSender(new GmailSender(client, tokens), settings, new EmailTestClock(), logs);
        Assert.IsFalse(await sender.SendAsync(Request(), CancellationToken.None));
        Assert.IsTrue(logs.Messages.Any(message => message.Contains("network", StringComparison.Ordinal)));
        Assert.IsFalse(logs.Messages.Any(message => message.Contains("secret-token", StringComparison.Ordinal)));
        Assert.IsEmpty(logs.Exceptions);
    }

    [TestMethod]
    [DataRow("foundation", "bestuur@blokhutdewildert.nl")]
    [DataRow("association", "info@scpp.nl")]
    public async Task SendsCompleteMimeMessageWithFixedRecipientsAndSafeReplyTo(string source, string to)
    {
        using var stub = new GmailHttpStub();
        var clock = new EmailTestClock();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var sender = new GmailContactEmailSender(new GmailSender(http, tokens), Settings(), clock, NullLogger<GmailContactEmailSender>.Instance);
        Assert.IsTrue(await sender.SendAsync(Request(source), CancellationToken.None));
        Assert.HasCount(2, stub.Requests);
        var requests = stub.Requests.ToArray();
        Assert.AreEqual("https://oauth2.googleapis.com/token", requests[0].Url);
        Assert.AreEqual("grant_type=refresh_token&client_id=client%2Bid&client_secret=secret%26&refresh_token=refresh%2F", requests[0].Body);
        Assert.AreEqual("https://gmail.googleapis.com/gmail/v1/users/me/messages/send", requests[1].Url);
        Assert.AreEqual("Bearer access", requests[1].Authorization);
        using var json = JsonDocument.Parse(requests[1].Body);
        var raw = json.RootElement.GetProperty("raw").GetString()!;
        var padded = raw.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight((padded.Length + 3) / 4 * 4, '=');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
        var parts = mime.Split("\r\n\r\n", 2);
        var from = source == "foundation" ? "noreply@blokhutdewildert.nl" : "noreply@scpp.nl";
        StringAssert.Contains(parts[0], $"From: {from}\r\nTo: {to}\r\nReply-To: renter@example.org");
        StringAssert.Contains(parts[0], "Content-Type: text/plain; charset=utf-8");
        Assert.IsFalse(parts[0].Contains("Bcc:"));
        var subject = parts[0].Split("Subject: =?utf-8?B?")[1].Split("?=")[0];
        Assert.AreEqual(source == "foundation" ? "Contact stichting – Bezichtiging" : "Contact vereniging", Encoding.UTF8.GetString(Convert.FromBase64String(subject)));
        var body = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
        foreach (var value in new[] { "José Jansen", "renter@example.org", "Eén vraag:\r\nKunnen wij koffie zetten?" }) {
            StringAssert.Contains(body, value);
        }

        StringAssert.Contains(body, source == "foundation" ? "Telefoon: 0123456789" : "Naam kind: Zoë");
        Assert.IsFalse(parts[0].Contains(source == "foundation" ? "info@scpp.nl" : "bestuur@blokhutdewildert.nl"));
    }

    [TestMethod]
    [DataRow("question", "Algemene vraag")]
    [DataRow("viewing", "Bezichtiging")]
    [DataRow("other", "Anders")]
    public void FoundationSubjectsAndMissingPhoneAreReadable(string subject, string label)
    {
        var raw = ContactEmailMessage.Create(Request() with { Subject = subject, Phone = null }, Settings(), DateTimeOffset.UtcNow);
        var encoded = raw.Replace('-', '+').Replace('_', '/');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '=')));
        var body = Encoding.UTF8.GetString(Convert.FromBase64String(mime.Split("\r\n\r\n", 2)[1]));
        StringAssert.Contains(body, "Telefoon: Niet opgegeven");
        StringAssert.Contains(body, $"Onderwerp: {label}");
    }

    [TestMethod]
    public async Task UnauthorizedSendInvalidatesCacheWithoutRetryingTheMessage()
    {
        using var stub = new GmailHttpStub { GmailStatus = HttpStatusCode.Unauthorized };
        var clock = new EmailTestClock();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var logger = new EmailLogRecorder();
        var sender = new GmailContactEmailSender(new GmailSender(http, tokens), Settings(), clock, logger);
        Assert.IsFalse(await sender.SendAsync(Request(), CancellationToken.None));
        Assert.HasCount(2, stub.Requests);
        CollectionAssert.AreEqual(new[] { "Contact email unavailable (gmail-unauthorized)" }, logger.Messages);

        stub.GmailStatus = HttpStatusCode.OK;
        stub.OAuthResponse = "{\"access_token\":\"renewed\",\"expires_in\":3600,\"token_type\":\"Bearer\"}";
        Assert.IsTrue(await sender.SendAsync(Request(), CancellationToken.None));
        var requests = stub.Requests.ToArray();
        Assert.HasCount(4, requests);
        Assert.AreEqual("https://oauth2.googleapis.com/token", requests[2].Url);
        Assert.AreEqual("Bearer renewed", requests[3].Authorization);
    }

    [TestMethod]
    public void SettingsFailAtStartupWithoutLeakingSecrets()
    {
        foreach (var json in new[] { "{secret-data", "null", "{}", "{\"client_id\":\"secret-data\"}" })
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["ContactEmail:FoundationFrom"] = "noreply@blokhutdewildert.nl", ["ContactEmail:AssociationFrom"] = "noreply@scpp.nl", ["ContactEmail:FoundationTo"] = "bestuur@blokhutdewildert.nl", ["ContactEmail:AssociationTo"] = "info@scpp.nl", ["CONTACT_GMAIL_OAUTH_JSON"] = json
            }).Build();
            var exception = Assert.Throws<InvalidOperationException>(() => ContactEmailConfiguration.Load(config));
            Assert.IsFalse(exception.ToString().Contains("secret-data"));
        }
    }

    [TestMethod]
    public void SettingsValidateEveryMailboxAndRequireAllCredentialFields()
    {
        var values = new Dictionary<string, string?> {
            ["ContactEmail:FoundationFrom"] = "noreply@blokhutdewildert.nl",
            ["ContactEmail:AssociationFrom"] = "noreply@scpp.nl",
            ["ContactEmail:FoundationTo"] = "bestuur@blokhutdewildert.nl",
            ["ContactEmail:AssociationTo"] = "info@scpp.nl",
            ["CONTACT_GMAIL_OAUTH_JSON"] = "{\"client_id\":\"client\",\"client_secret\":\"secret\",\"refresh_token\":\"refresh\"}"
        };
        var valid = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Assert.AreEqual("bestuur@blokhutdewildert.nl", ContactEmailConfiguration.Load(valid).Recipient("foundation"));
        Assert.AreEqual("info@scpp.nl", ContactEmailConfiguration.Load(valid).Recipient("association"));
        Assert.AreEqual("noreply@blokhutdewildert.nl", ContactEmailConfiguration.Load(valid).Sender("foundation"));
        Assert.AreEqual("noreply@scpp.nl", ContactEmailConfiguration.Load(valid).Sender("association"));
        foreach (var key in values.Keys)
        {
            var missing = new Dictionary<string, string?>(values) { [key] = null };
            Assert.Throws<InvalidOperationException>(() => ContactEmailConfiguration.Load(
                new ConfigurationBuilder().AddInMemoryCollection(missing).Build()));
        }
        Assert.Throws<ArgumentException>(() => Settings().Recipient("unknown"));
        Assert.Throws<ArgumentException>(() => Settings().Sender("unknown"));

        // The single ContactEmail:From of earlier versions is no longer read.
        var legacy = new Dictionary<string, string?>(values) { ["ContactEmail:FoundationFrom"] = null, ["ContactEmail:AssociationFrom"] = null, ["ContactEmail:From"] = "noreply@scpp.nl" };
        Assert.Throws<InvalidOperationException>(() => ContactEmailConfiguration.Load(
            new ConfigurationBuilder().AddInMemoryCollection(legacy).Build()));
    }

    [TestMethod]
    public async Task FailureLogsNeverIncludeProviderBodiesCredentialsOrContactFields()
    {
        using var stub = new GmailHttpStub { GmailStatus = HttpStatusCode.Forbidden, GmailResponse = "private provider body" };
        var clock = new EmailTestClock();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var logger = new EmailLogRecorder();
        var sender = new GmailContactEmailSender(new GmailSender(http, tokens), Settings(), clock, logger);
        Assert.IsFalse(await sender.SendAsync(Request(), CancellationToken.None));
        CollectionAssert.AreEqual(new[] { "Contact email unavailable (gmail-rejected)" }, logger.Messages);
    }
}

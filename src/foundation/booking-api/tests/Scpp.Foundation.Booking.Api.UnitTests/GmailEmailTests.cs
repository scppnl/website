using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class GmailEmailTests
{
    private const string BookingId = "0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d";

    private static BookingEmailSettings Settings(string manageUrl = ManagementHost.ManageUrl) => new("noreply@scpp.nl", "verhuur@scpp.nl", new(manageUrl),
        new() { ClientId = "client+id", ClientSecret = "secret&", RefreshToken = "refresh/" });

    private static BookingRequestDto Request() => new() {
        Name = "José Jansen", Email = "renter@example.org", Organisation = "Groep & co", Phone = "0123456789",
        Building = "beide", GroupType = "family", Date = new(2027, 6, 5), Dayparts = ["middag", "ochtend"],
        Guests = 30, Remarks = "Eén vraag:\nKunnen wij koffie zetten?\nBcc: nobody@example.org", TurnstileToken = "private-token"
    };

    [TestMethod]
    public async Task ProviderExceptionDataNeverEntersLogs()
    {
        using var stub = new GmailHttpStub();
        stub.Respond = (_, _) => throw new HttpRequestException("secret-token and private message");
        var logs = new EmailLogRecorder();
        var settings = Settings();
        using var tokens = new GmailTokenProvider(stub, settings.Credentials, new EmailTestClock());
        using var client = stub.CreateClient("");
        var sender = new GmailBookingEmailSender(new GmailSender(client, tokens), settings, new EmailTestClock(), logs);
        Assert.IsFalse(await sender.SendAsync(Request(), BookingId, CancellationToken.None));
        Assert.IsTrue(logs.Messages.Any(message => message.Contains("network", StringComparison.Ordinal)));
        Assert.IsFalse(logs.Messages.Any(message => message.Contains("secret-token", StringComparison.Ordinal)));
        Assert.IsEmpty(logs.Exceptions);
    }

    [TestMethod]
    public async Task SendsCompleteMimeMessageWithFixedRecipientsAndSafeReplyTo()
    {
        using var stub = new GmailHttpStub();
        var clock = new EmailTestClock();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var sender = new GmailBookingEmailSender(new GmailSender(http, tokens), Settings(), clock, NullLogger<GmailBookingEmailSender>.Instance);
        Assert.IsTrue(await sender.SendAsync(Request(), BookingId, CancellationToken.None));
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
        StringAssert.Contains(parts[0], "From: \"Blokhut De Wildert\" <noreply@scpp.nl>\r\nTo: verhuur@scpp.nl\r\nReply-To: renter@example.org");
        StringAssert.Contains(parts[0], "Content-Type: text/plain; charset=utf-8");
        Assert.IsFalse(parts[0].Contains("Bcc:"));
        var subject = parts[0].Split("Subject: =?utf-8?B?")[1].Split("?=")[0];
        Assert.AreEqual("Nieuwe verhuuraanvraag – 05-06-2027", Encoding.UTF8.GetString(Convert.FromBase64String(subject)));
        var body = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
        foreach (var value in new[] { "José Jansen", "Groep & co", "0123456789", "renter@example.org", "Beide gebouwen",
            "Gezin of familie", "05-06-2027", "ochtend, middag", "30", "Eén vraag:\r\nKunnen wij koffie zetten?", "moet nog worden bevestigd" }) {
            StringAssert.Contains(body, value);
        }

        Assert.IsFalse(mime.Contains("private-token"));
        Assert.IsFalse(body.Contains("private-token"));
    }

    [TestMethod]
    [DataRow("https://example.org/beheer/reserveringen")]
    [DataRow("https://example.org/beheer/reserveringen/")]
    [DataRow("https://example.org/beheer/reserveringen?x=1")]
    public void TheTeamMailLinksToTheReservation(string manageUrl)
    {
        var raw = BookingEmailMessage.Create(Request(), BookingId, Settings(manageUrl), DateTimeOffset.UtcNow);
        var encoded = raw.Replace('-', '+').Replace('_', '/');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '=')));
        var body = Encoding.UTF8.GetString(Convert.FromBase64String(mime.Split("\r\n\r\n", 2)[1]));

        StringAssert.Contains(body, "Bekijk de aanvraag en keur hem goed of af op https://example.org/beheer/reserveringen/" + BookingId + "\r\n");
        StringAssert.Contains(body, "Beantwoord deze e-mail om de aanvrager te bereiken.");
        Assert.IsFalse(body.Contains("Beheer de reservering"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("/beheer/reserveringen")]
    [DataRow("http://example.org/beheer/reserveringen")]
    public void ASettingThatIsNotAnHttpsUrlStopsTheApiFromStarting(string? manageUrl)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["BookingEmail:From"] = "noreply@scpp.nl", ["BookingEmail:To"] = "verhuur@scpp.nl", ["BookingEmail:ManageUrl"] = manageUrl,
            ["BOOKING_GMAIL_OAUTH_JSON"] = "{\"client_id\":\"client\",\"client_secret\":\"secret\",\"refresh_token\":\"refresh\"}",
        }).Build();

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => BookingEmailSettings.Load(configuration));

        StringAssert.Contains(exception.Message, "BookingEmail:ManageUrl");
    }

    [TestMethod]
    public void OptionalFieldsAndSingleDaypartAreReadable()
    {
        var raw = BookingEmailMessage.Create(new() { Name = "Test", Email = "a@example.org", Building = "terrein",
            GroupType = "other", Date = new(2027, 6, 5), Dayparts = ["avond"], Guests = 1 }, BookingId, Settings(), DateTimeOffset.UtcNow);
        var encoded = raw.Replace('-', '+').Replace('_', '/');
        var mime = Encoding.UTF8.GetString(Convert.FromBase64String(encoded.PadRight((encoded.Length + 3) / 4 * 4, '=')));
        var body = Encoding.UTF8.GetString(Convert.FromBase64String(mime.Split("\r\n\r\n", 2)[1]));
        StringAssert.Contains(body, "Organisatie: Niet opgegeven");
        StringAssert.Contains(body, "Telefoon: Niet opgegeven");
        StringAssert.Contains(body, "Alleen buitenterrein");
        StringAssert.Contains(body, "Dagdelen: avond");
    }

    [TestMethod]
    public async Task UnauthorizedSendInvalidatesCacheWithoutRetryingTheMessage()
    {
        using var stub = new GmailHttpStub { GmailStatus = HttpStatusCode.Unauthorized };
        var clock = new EmailTestClock();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var logger = new EmailLogRecorder();
        var sender = new GmailBookingEmailSender(new GmailSender(http, tokens), Settings(), clock, logger);
        Assert.IsFalse(await sender.SendAsync(Request(), BookingId, CancellationToken.None));
        Assert.HasCount(2, stub.Requests);
        CollectionAssert.AreEqual(new[] { "Booking email unavailable (gmail-unauthorized)" }, logger.Messages);

        stub.GmailStatus = HttpStatusCode.OK;
        stub.OAuthResponse = "{\"access_token\":\"renewed\",\"expires_in\":3600,\"token_type\":\"Bearer\"}";
        Assert.IsTrue(await sender.SendAsync(Request(), BookingId, CancellationToken.None));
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
                ["BookingEmail:From"] = "noreply@scpp.nl", ["BookingEmail:To"] = "verhuur@scpp.nl", ["BOOKING_GMAIL_OAUTH_JSON"] = json
            }).Build();
            var exception = Assert.Throws<InvalidOperationException>(() => BookingEmailSettings.Load(config));
            Assert.IsFalse(exception.ToString().Contains("secret-data"));
        }
    }

    [TestMethod]
    public async Task FailureLogsNeverIncludeProviderBodiesCredentialsOrBookingFields()
    {
        using var stub = new GmailHttpStub { GmailStatus = HttpStatusCode.Forbidden, GmailResponse = "private provider body" };
        var clock = new EmailTestClock();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var logger = new EmailLogRecorder();
        var sender = new GmailBookingEmailSender(new GmailSender(http, tokens), Settings(), clock, logger);
        Assert.IsFalse(await sender.SendAsync(Request(), BookingId, CancellationToken.None));
        CollectionAssert.AreEqual(new[] { "Booking email unavailable (gmail-rejected)" }, logger.Messages);
    }
}

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class GmailRenterEmailSenderTests
{
    private static BookingEmailSettings Settings() => new("noreply@scpp.nl", "verhuur@scpp.nl", new(ManagementHost.ManageUrl),
        new() { ClientId = "client", ClientSecret = "secret", RefreshToken = "refresh" });

    private static RenterEmail Email() => new(new BookingRecord
    {
        Id = ManagementApi.FirstId,
        Status = BookingStatus.Approved,
        Renter = new("Anne de Vries", "", "anne@example.org", ""),
        Building = "groot",
        GroupType = "family",
        Date = new(2099, 6, 4),
        Dayparts = ["ochtend"],
        Guests = 10,
        Remarks = "",
        SubmittedAt = DateTimeOffset.Parse("2026-12-01T10:00:00Z"),
        History = [],
        ExpiresAt = DateTimeOffset.Parse("2100-01-01T00:00:00Z"),
    }, BookingHistoryEvent.StatusChanged, "Een privé opmerking");

    [TestMethod]
    public async Task AnAcceptedMailLogsOnlyTheBookingIdAndGmailsMessageId()
    {
        using var stub = new GmailHttpStub();
        var clock = new EmailTestClock();
        var logs = new Recorder();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var sender = new GmailRenterEmailSender(new GmailSender(http, tokens), Settings(), clock, logs);

        Assert.IsTrue(await sender.SendAsync(Email(), CancellationToken.None));

        Assert.HasCount(1, logs.Messages);
        StringAssert.Contains(logs.Messages[0], ManagementApi.FirstId);
        Assert.IsFalse(logs.Messages.Any(message => message.Contains("anne@example.org", StringComparison.Ordinal) || message.Contains("privé", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task AFailureIsOnlyLoggedByCategory()
    {
        using var stub = new GmailHttpStub();
        stub.Respond = (_, _) => throw new HttpRequestException("secret-token and private message");
        var clock = new EmailTestClock();
        var logs = new Recorder();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var sender = new GmailRenterEmailSender(new GmailSender(http, tokens), Settings(), clock, logs);

        Assert.IsFalse(await sender.SendAsync(Email(), CancellationToken.None));

        Assert.IsTrue(logs.Messages.Any(message => message.Contains("network", StringComparison.Ordinal)));
        Assert.IsFalse(logs.Messages.Any(message => message.Contains("secret-token", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task AnAddressThatIsNotAMailboxIsNotSentAndNotLogged()
    {
        using var stub = new GmailHttpStub();
        var clock = new EmailTestClock();
        var logs = new Recorder();
        using var tokens = new GmailTokenProvider(stub, Settings().Credentials, clock);
        using var http = stub.CreateClient("");
        var sender = new GmailRenterEmailSender(new GmailSender(http, tokens), Settings(), clock, logs);
        var email = Email() with { Booking = Email().Booking with { Renter = new("A", "", "not an address", "") } };

        Assert.IsFalse(await sender.SendAsync(email, CancellationToken.None));

        Assert.IsEmpty(stub.Requests);
        Assert.IsFalse(logs.Messages.Any(message => message.Contains("not an address", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task ProductionRegistrationsSendRenterMailThroughTheSharedGmailClients()
    {
        using var oauth = new GmailHttpStub();
        using var gmail = new GmailHttpStub();
        await using var app = BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            ManagementHost.Configure(builder);
            builder.Services.AddHttpClient<TurnstileVerifier>().ConfigurePrimaryHttpMessageHandler(() => new SiteverifyStub());
            builder.Services.AddHttpClient(FirestoreClients.Rest).ConfigurePrimaryHttpMessageHandler(() => new FakeFirestore());
            builder.Services.AddHttpClient(FirestoreClients.Metadata).ConfigurePrimaryHttpMessageHandler(() => new MetadataServerStub());
            builder.Services.AddHttpClient(GmailClients.OAuth).ConfigurePrimaryHttpMessageHandler(() => oauth);
            builder.Services.AddHttpClient(GmailClients.Send).ConfigurePrimaryHttpMessageHandler(() => gmail);
        });
        await app.StartAsync();
        using var scope = app.Services.CreateScope();

        var accepted = await scope.ServiceProvider.GetRequiredService<IRenterEmailSender>().SendAsync(Email(), CancellationToken.None);

        Assert.IsTrue(accepted);
        Assert.AreEqual("https://gmail.googleapis.com/gmail/v1/users/me/messages/send", gmail.Requests.Single().Url);
        using var json = JsonDocument.Parse(gmail.Requests.Single().Body);
        Assert.IsTrue(json.RootElement.TryGetProperty("raw", out _));
    }

    private sealed class Recorder : ILogger<GmailRenterEmailSender>
    {
        internal List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}

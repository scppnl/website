using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class GmailHostTests
{
    [TestMethod]
    public async Task ProductionRegistrationsSendBookingsAndShareTheNamedOAuthClientAndTokenCache()
    {
        using var verification = new SiteverifyStub();
        using var oauth = new GmailHttpStub();
        using var gmail = new GmailHttpStub();
        await using var app = BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            builder.Configuration["BOOKING_TURNSTILE_SECRET_KEY"] = "test-secret";
            builder.Configuration["Turnstile:AllowedHostnames:0"] = "blokhutdewildert.nl";
            builder.Configuration["Booking:Firestore:ProjectId"] = "scpp-test-project";
            builder.Configuration["BookingEmail:From"] = "noreply@scpp.nl";
            builder.Configuration["BookingEmail:To"] = "verhuur@scpp.nl";
            builder.Configuration["BOOKING_GMAIL_OAUTH_JSON"] = "{\"client_id\":\"client\",\"client_secret\":\"secret\",\"refresh_token\":\"refresh\"}";
            builder.Services.AddHttpClient<TurnstileVerifier>().ConfigurePrimaryHttpMessageHandler(() => verification);
            builder.Services.AddHttpClient(FirestoreClients.Rest).ConfigurePrimaryHttpMessageHandler(() => new FakeFirestore());
            builder.Services.AddHttpClient(FirestoreClients.Metadata).ConfigurePrimaryHttpMessageHandler(() => new MetadataServerStub());
            builder.Services.AddHttpClient(GmailClients.OAuth).ConfigurePrimaryHttpMessageHandler(() => oauth);
            // Change only the existing client's transport. Re-registering the
            // sender here would hide a missing production IBookingEmailSender mapping.
            builder.Services.AddHttpClient(GmailClients.Send).ConfigurePrimaryHttpMessageHandler(() => gmail);
        });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        // Dotless addresses remain accepted, as in the original API and Angular form.
        foreach (var (address, submissionId) in new[] { ("renter@example.org", "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b"), ("renter@localhost", "9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d") })
        {
            using var response = await client.PostAsJsonAsync("/bookings", new BookingRequestDto {
                Name = "Test Renter", Email = address, Building = "groot", GroupType = "family",
                Date = new(2099, 6, 4), Dayparts = ["ochtend"], Guests = 10, TurnstileToken = "fresh-token", SubmissionId = submissionId
            }, BookingJsonContext.Default.BookingRequestDto);
            Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        }
        Assert.HasCount(1, oauth.Requests, "Typed senders must share the singleton token cache.");
        Assert.AreEqual("https://oauth2.googleapis.com/token", oauth.Requests.Single().Url);
        Assert.HasCount(2, gmail.Requests);
        Assert.IsTrue(gmail.Requests.All(request => request.Url == "https://gmail.googleapis.com/gmail/v1/users/me/messages/send" && request.Authorization == "Bearer access"));
        Assert.AreEqual(2, verification.Calls);
    }
}

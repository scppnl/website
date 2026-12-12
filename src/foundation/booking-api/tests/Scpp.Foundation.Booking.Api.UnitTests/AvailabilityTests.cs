using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class AvailabilityTests
{
    private const string AllowedOrigin = "https://booking.example.org";
    private readonly FakeFirestore firestore = new();
    private WebApplication app = null!;
    private HttpClient client = null!;

    [TestInitialize]
    public async Task Start()
    {
        app = BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            builder.Configuration["BOOKING_TURNSTILE_SECRET_KEY"] = "test-secret";
            builder.Configuration["Turnstile:AllowedHostnames:0"] = "blokhutdewildert.nl";
            builder.Configuration["Booking:Firestore:ProjectId"] = "scpp-test-project";
            builder.Configuration["BookingEmail:From"] = "noreply@scpp.nl";
            builder.Configuration["BookingEmail:To"] = "verhuur@scpp.nl";
            builder.Configuration["BOOKING_GMAIL_OAUTH_JSON"] = "{\"client_id\":\"client\",\"client_secret\":\"secret\",\"refresh_token\":\"refresh\"}";
            builder.Configuration["Cors:AllowedOrigins:0"] = AllowedOrigin;
            builder.Services.AddSingleton<IBookingEmailSender>(new BookingEmailStub());
            builder.Services.AddHttpClient(FirestoreClients.Rest).ConfigurePrimaryHttpMessageHandler(() => firestore);
            builder.Services.AddHttpClient(FirestoreClients.Metadata).ConfigurePrimaryHttpMessageHandler(() => new MetadataServerStub());
        });
        await app.StartAsync();
        client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
    }

    [TestCleanup]
    public async Task Stop()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    [TestMethod]
    public async Task TheTakenDaypartsOfARangeAreAnsweredByDateAndThenDaypartInDayOrder()
    {
        firestore.SeedSlot("2027-03-13", "avond");
        firestore.SeedSlot("2027-03-14", "ochtend");
        firestore.SeedSlot("2027-03-13", "ochtend");
        firestore.SeedSlot("2027-03-20", "ochtend");

        using var response = await client.GetAsync("/bookings/availability?from=2027-03-13&to=2027-03-14");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        var data = body.RootElement.GetProperty("data");
        Assert.AreEqual("2027-03-13", data.GetProperty("from").GetString());
        Assert.AreEqual("2027-03-14", data.GetProperty("to").GetString());
        Assert.AreEqual("[{\"date\":\"2027-03-13\",\"daypart\":\"ochtend\"},{\"date\":\"2027-03-13\",\"daypart\":\"avond\"},{\"date\":\"2027-03-14\",\"daypart\":\"ochtend\"}]",
            data.GetProperty("taken").GetRawText());
        Assert.AreEqual(JsonValueKind.Null, body.RootElement.GetProperty("error").ValueKind);
        CollectionAssert.AreEquivalent(new[] { "from", "to", "taken" }, data.EnumerateObject().Select(property => property.Name).ToArray());
    }

    [TestMethod]
    public async Task ANothingTakenRangeIsAnEmptyList()
    {
        using var response = await client.GetAsync("/bookings/availability?from=2027-03-13&to=2027-03-13");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual(0, body.RootElement.GetProperty("data").GetProperty("taken").GetArrayLength());
    }

    [TestMethod]
    public async Task TheAnswerNeverHoldsABookingIdRenterBuildingOrStatus()
    {
        var booking = StorageHarness.Booking("3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b");
        using (var harness = new StorageHarness()) {
            await harness.Bookings.CreateAsync(booking with { Status = Contracts.BookingStatus.Approved }, CancellationToken.None);
            firestore.Seed("booking-requests", booking.Id, harness.Firestore.Fields("booking-requests", booking.Id));
        }

        foreach (var slot in Storage.BookingSlotRecord.For(booking)) {
            using var content = Storage.SlotDocumentWriter.ToContent(slot);
            firestore.Seed("booking-slots", slot.Id, JsonNode.Parse(await content.ReadAsStringAsync())!["fields"]!.AsObject());
        }

        using var response = await client.GetAsync("/bookings/availability?from=2027-03-01&to=2027-03-31");
        var text = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"daypart\":\"ochtend\"", text, StringComparison.Ordinal);
        foreach (var secret in new[] { booking.Id, "Test Renter", "Test Organisation", "renter@example.org", "0123456789", "beide", "family", "approved", "requested", "Booking test", "bookingId", "status", "building" }) {
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.IsFalse(firestore.Requests.Any(request => request.Uri.AbsolutePath.Contains("booking-requests", StringComparison.Ordinal)),
            "Availability never reads a booking document, only slots.");
    }

    [TestMethod]
    public async Task TheAnswerIsNotCachedWhetherItWorkedOrNot()
    {
        using var ok = await client.GetAsync("/bookings/availability?from=2027-03-13&to=2027-03-13");
        using var refused = await client.GetAsync("/bookings/availability?from=2027-03-13");

        Assert.AreEqual("no-store", ok.Headers.CacheControl!.ToString());
        Assert.AreEqual(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.AreEqual("no-store", refused.Headers.CacheControl!.ToString());
    }

    [TestMethod]
    public async Task NoSignInIsNeeded()
    {
        client.DefaultRequestHeaders.Authorization = null;

        using var response = await client.GetAsync("/bookings/availability?from=2027-03-13&to=2027-03-13");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    [DataRow("", "", "from,to")]
    [DataRow("2027-03-13", "", "to")]
    [DataRow("", "2027-03-13", "from")]
    [DataRow("2027-3-13", "2027-03-14", "from")]
    [DataRow("13-03-2027", "14-03-2027", "from,to")]
    [DataRow("2027-03-13T00:00:00", "2027-03-14", "from")]
    [DataRow("2027-02-30", "2027-03-14", "from")]
    [DataRow("2027-03-14", "2027-03-13", "to")]
    [DataRow("2027-01-01", "2027-04-04", "to")]
    public async Task AMissingMalformedBackwardsOrTooLongRangeIs400WithTheFieldsToBlame(string from, string to, string fields)
    {
        using var response = await client.GetAsync($"/bookings/availability?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        var error = body.RootElement.GetProperty("error");
        Assert.AreEqual("validation-failed", error.GetProperty("code").GetString());
        CollectionAssert.AreEquivalent(fields.Split(','), error.GetProperty("fields").EnumerateObject().Select(property => property.Name).ToArray());
        Assert.IsEmpty(firestore.Requests, "A refused range never reaches Firestore.");
    }

    [TestMethod]
    public async Task AParameterThatIsAbsentIsRefusedLikeABlankOne()
    {
        using var response = await client.GetAsync("/bookings/availability");

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [TestMethod]
    [DataRow("2027-01-01", "2027-04-02", HttpStatusCode.OK, DisplayName = "92 days, both ends included")]
    [DataRow("2027-01-01", "2027-04-03", HttpStatusCode.BadRequest, DisplayName = "93 days")]
    [DataRow("2027-03-13", "2027-03-13", HttpStatusCode.OK, DisplayName = "one day")]
    [DataRow("2027-02-27", "2027-03-01", HttpStatusCode.OK, DisplayName = "across a month end")]
    public async Task TheRangeIsAtMost92DaysInclusive(string from, string to, HttpStatusCode expected)
    {
        using var response = await client.GetAsync($"/bookings/availability?from={from}&to={to}");

        Assert.AreEqual(expected, response.StatusCode);
    }

    [TestMethod]
    public async Task SlotsThatCannotBeReadAnswer503WithoutDetails()
    {
        firestore.Fail = HttpStatusCode.InternalServerError;

        using var response = await client.GetAsync("/bookings/availability?from=2027-03-13&to=2027-03-13");
        var text = await response.Content.ReadAsStringAsync();

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("\"code\":\"unavailable\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", text, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ASlotWithAnUnknownDaypartAnswers503EvenWhenItsIdAgrees()
    {
        firestore.SeedSlot("2027-03-13", "ochtend");
        var fields = firestore.Fields("booking-slots", "2027-03-13-ochtend");
        fields["daypart"] = JsonNode.Parse("""{"stringValue":"nacht"}""");
        firestore.Seed("booking-slots", "2027-03-13-nacht", fields);

        using var response = await client.GetAsync("/bookings/availability?from=2027-03-13&to=2027-03-13");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("nacht", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ASlotThatDoesNotHaveTheDocumentedShapeAnswers503()
    {
        firestore.SeedSlot("2027-03-13", "ochtend");
        var fields = firestore.Fields("booking-slots", "2027-03-13-ochtend");
        fields["daypart"] = JsonNode.Parse("""{"stringValue":"nacht"}""");
        firestore.Seed("booking-slots", "2027-03-13-ochtend", fields);

        using var response = await client.GetAsync("/bookings/availability?from=2027-03-13&to=2027-03-13");

        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [TestMethod]
    [DataRow("GET", true)]
    [DataRow("POST", true)]
    [DataRow("DELETE", false)]
    public async Task CorsAllowsGetNextToPostAndNothingElse(string method, bool allowed)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/bookings/availability");
        request.Headers.Add("Origin", AllowedOrigin);
        request.Headers.Add("Access-Control-Request-Method", method);
        using var response = await client.SendAsync(request);

        var methods = response.Headers.TryGetValues("Access-Control-Allow-Methods", out var values)
            ? string.Join(',', values).Split(',', StringSplitOptions.TrimEntries)
            : [];
        Assert.AreEqual(allowed, methods.Contains(method));
    }

    [TestMethod]
    public async Task ACrossOriginAnswerExposesTheTraceIdAndAllowsNoCredentials()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/bookings/availability?from=2027-03-13&to=2027-03-13");
        request.Headers.Add("Origin", AllowedOrigin);
        using var response = await client.SendAsync(request);

        Assert.AreEqual(AllowedOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.AreEqual("X-Trace-Id", response.Headers.GetValues("Access-Control-Expose-Headers").Single());
        Assert.IsFalse(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [TestMethod]
    public async Task OnlyGetIsAllowedOnTheRoute()
    {
        using var response = await client.PostAsync("/bookings/availability", new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));

        Assert.AreEqual(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [TestMethod]
    public async Task ThereIsNoApiPrefixedRoute()
    {
        using var response = await client.GetAsync("/api/bookings/availability?from=2027-03-13&to=2027-03-13");

        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
    }
}

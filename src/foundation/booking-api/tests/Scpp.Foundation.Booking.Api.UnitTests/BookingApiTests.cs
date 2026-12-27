using System.Net.Http.Json;
using System.Net;
using System.Text.Json;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingApiTests
{
    private const string AllowedOrigin = "https://booking.example.org";
    private WebApplication app = null!;
    private HttpClient client = null!;
    private readonly JwksStub jwks = new();
    private readonly SiteverifyStub verification = new();
    private readonly BookingEmailStub email = new();
    private readonly FakeFirestore firestore = new();
    private readonly MetadataServerStub metadata = new();
    private const string SubmissionId = "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b";

    [TestInitialize]
    public async Task Start()
    {
        app = BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"],
            builder => {
                ManagementHost.Configure(builder, jwks);
                builder.Configuration["Cors:AllowedOrigins:0"] = AllowedOrigin;
                builder.Services.AddHttpClient<TurnstileVerifier>()
                    .ConfigurePrimaryHttpMessageHandler(() => verification);
                builder.Services.AddSingleton<IBookingEmailSender>(email);
                builder.Services.AddHttpClient(FirestoreClients.Rest).ConfigurePrimaryHttpMessageHandler(() => firestore);
                builder.Services.AddHttpClient(FirestoreClients.Metadata).ConfigurePrimaryHttpMessageHandler(() => metadata);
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
    public async Task RootReturnsBookingApiAsPlainText()
    {
        using var response = await client.GetAsync("/");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("text/plain", response.Content.Headers.ContentType!.MediaType);
        Assert.AreEqual("Booking API", await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task ValidBookingIsStoredAndAnswers201WithItsIdAndStatus()
    {
        var request = new BookingRequestDto
        {
            Name = "Test Renter",
            Email = "renter@example.org",
            Building = "groot",
            GroupType = "family",
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
            Dayparts = ["ochtend"],
            Guests = 10,
            TurnstileToken = "fresh-token",
            SubmissionId = SubmissionId,
        };
        using var response = await client.PostAsJsonAsync("/bookings", request,
            BookingJsonContext.Default.BookingRequestDto);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
        Assert.AreEqual($"/bookings/{SubmissionId}", response.Headers.Location!.ToString());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var data = body.RootElement.GetProperty("data");
        Assert.AreEqual(SubmissionId, data.GetProperty("id").GetString());
        Assert.AreEqual("requested", data.GetProperty("status").GetString());
        CollectionAssert.AreEquivalent(new[] { "id", "status" }, data.EnumerateObject().Select(property => property.Name).ToArray());
        Assert.AreEqual(JsonValueKind.Null, body.RootElement.GetProperty("error").ValueKind);
        Assert.AreEqual(response.Headers.GetValues("X-Trace-Id").Single(), body.RootElement.GetProperty("trace").GetProperty("traceId").GetString());
        Assert.AreEqual(1, email.Calls);
        CollectionAssert.AreEqual(new[] { SubmissionId }, firestore.Ids("booking-requests").ToArray());
        var stored = firestore.Fields("booking-requests", SubmissionId);
        Assert.AreEqual("requested", stored["status"]!["stringValue"]!.GetValue<string>());
        Assert.IsTrue(stored["teamNotified"]!["booleanValue"]!.GetValue<bool>());
    }

    [TestMethod]
    public async Task ARequestBodyOverTheSizeLimitGets413InTheEnvelope()
    {
        var request = new BookingRequestDto { Remarks = new string('a', 40_000) };

        using var response = await client.PostAsJsonAsync("/bookings", request, BookingJsonContext.Default.BookingRequestDto);

        Assert.AreEqual(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var error = body.RootElement.GetProperty("error");
        Assert.AreEqual(413, error.GetProperty("status").GetInt32());
        Assert.AreEqual("bad-request", error.GetProperty("code").GetString());
        Assert.AreEqual(response.Headers.GetValues("X-Trace-Id").Single(), body.RootElement.GetProperty("trace").GetProperty("traceId").GetString());
        Assert.AreEqual(0, verification.Calls);
        Assert.IsEmpty(firestore.Requests);
    }

    [TestMethod]
    public async Task ABookingWithEveryFieldAtItsLimitInNonAsciiTextFitsTheSizeLimit()
    {
        // The serializer escapes each of these characters to six bytes, the largest a character gets.
        var request = new BookingRequestDto
        {
            Name = new string('é', 200),
            Organisation = new string('é', 200),
            Email = "renter@" + new string('é', 243) + ".org",
            Phone = new string('é', 50),
            Remarks = new string('é', 2000),
            Building = "groot",
            GroupType = "business",
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)),
            Dayparts = ["ochtend", "middag", "avond"],
            Guests = 65,
            TurnstileToken = new string('t', 2048),
            SubmissionId = SubmissionId,
        };
        Assert.AreEqual(254, request.Email.Length);

        using var response = await client.PostAsJsonAsync("/bookings", request, BookingJsonContext.Default.BookingRequestDto);

        Assert.AreEqual(HttpStatusCode.Created, response.StatusCode);
    }

    [TestMethod]
    public async Task InvalidBookingReturnsSerializedFieldErrors()
    {
        using var response = await client.PostAsJsonAsync("/bookings", new BookingRequestDto(),
            BookingJsonContext.Default.BookingRequestDto);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var error = body.RootElement.GetProperty("error");
        Assert.AreEqual(400, error.GetProperty("status").GetInt32());
        Assert.AreEqual("validation-failed", error.GetProperty("code").GetString());
        CollectionAssert.AreEquivalent(
            new[] { "name", "email", "building", "groupType", "date", "dayparts", "guests", "turnstileToken", "submissionId" },
            error.GetProperty("fields").EnumerateObject().Select(field => field.Name).ToArray());
        Assert.AreEqual(0, verification.Calls);
        Assert.AreEqual(0, email.Calls);
        Assert.IsEmpty(firestore.Requests);
    }

    [TestMethod]
    [DataRow("{\"success\":false,\"error-codes\":[\"timeout-or-duplicate\"]}", HttpStatusCode.Forbidden)]
    [DataRow("{\"success\":true,\"hostname\":\"blokhutdewildert.nl\",\"action\":\"contact\"}", HttpStatusCode.Forbidden)]
    [DataRow("{\"success\":true,\"hostname\":\"untrusted.example.org\",\"action\":\"booking\"}", HttpStatusCode.Forbidden)]
    [DataRow("invalid-json", HttpStatusCode.ServiceUnavailable)]
    public async Task VerificationFailuresReturnSerializedProblems(string providerResponse, HttpStatusCode status)
    {
        verification.Response = providerResponse;
        using var response = await client.PostAsync("/bookings", new StringContent(
            "{\"submissionId\":\"3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b\",\"name\":\"Renter\",\"email\":\"renter@example.org\",\"building\":\"groot\",\"groupType\":\"family\",\"date\":\"2099-06-04\",\"dayparts\":[\"ochtend\"],\"guests\":10,\"turnstileToken\":\"token\"}",
            Encoding.UTF8, "application/json"));
        Assert.AreEqual(status, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var error = body.RootElement.GetProperty("error");
        Assert.AreEqual((int)status, error.GetProperty("status").GetInt32());
        Assert.AreEqual(status == HttpStatusCode.Forbidden ? "verification-failed" : "unavailable", error.GetProperty("code").GetString());
        Assert.AreEqual(1, verification.Calls);
        Assert.AreEqual(0, email.Calls);
        Assert.IsEmpty(firestore.Ids("booking-requests"), "Nothing is stored for a booking that failed verification.");
    }

    [TestMethod]
    public async Task FormerApiPrefixedRouteRemainsAbsent()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/bookings") {
            Content = JsonContent.Create(new BookingRequestDto(), BookingJsonContext.Default.BookingRequestDto) };
        request.Headers.Authorization = new("Bearer", TestTokens.Karin());
        using var response = await client.SendAsync(request);
        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual(0, verification.Calls);
    }

    [TestMethod]
    [DataRow("{", "application/json", null, HttpStatusCode.BadRequest)]
    [DataRow("hello", "text/plain", "karin", HttpStatusCode.UnsupportedMediaType)]
    // Routing answers a content type the route does not accept with its own endpoint, which carries no AllowAnonymous.
    [DataRow("hello", "text/plain", null, HttpStatusCode.Unauthorized)]
    public async Task InvalidRequestBodyIsRejected(string body, string contentType, string? user, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/bookings") { Content = new StringContent(body, Encoding.UTF8, contentType) };
        if (user is not null) {
            request.Headers.Authorization = new("Bearer", TestTokens.Karin());
        }

        using var response = await client.SendAsync(request);

        Assert.AreEqual(status, response.StatusCode);
        using var envelope = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual((int)status, envelope.RootElement.GetProperty("error").GetProperty("status").GetInt32());
    }

    [TestMethod]
    public async Task ErrorResponsesToACorsRequestExposeTheTraceId()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/bookings") { Content = JsonContent.Create(new BookingRequestDto(), BookingJsonContext.Default.BookingRequestDto) };
        request.Headers.Add("Origin", AllowedOrigin);
        using var response = await client.SendAsync(request);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual(AllowedOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.AreEqual("X-Trace-Id", response.Headers.GetValues("Access-Control-Expose-Headers").Single());
        Assert.AreEqual(32, response.Headers.GetValues("X-Trace-Id").Single().Length);
    }

    [TestMethod]
    [DataRow(AllowedOrigin, true)]
    [DataRow("https://untrusted.example.org", false)]
    public async Task CorsOnlyAllowsConfiguredOrigin(string origin, bool allowed)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, "/bookings");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type,authorization,if-match");
        using var response = await client.SendAsync(request);

        Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
        Assert.AreEqual(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.IsFalse(response.Headers.Contains("Access-Control-Allow-Credentials"));
        if (allowed)
        {
            Assert.AreEqual(origin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
            CollectionAssert.AreEquivalent(new[] { "GET", "POST", "PUT" },
                string.Join(',', response.Headers.GetValues("Access-Control-Allow-Methods")).Split(',', StringSplitOptions.TrimEntries));
            CollectionAssert.AreEquivalent(new[] { "Authorization", "Content-Type", "If-Match" },
                string.Join(',', response.Headers.GetValues("Access-Control-Allow-Headers")).Split(',', StringSplitOptions.TrimEntries));
        }
    }

    [TestMethod]
    public void WildcardCorsOriginIsRejectedDuringBuild()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            BookingApi.Build(["--environment", "Testing"],
                builder => {
                    ConfigureTurnstile(builder);
                    builder.Configuration["Cors:AllowedOrigins:0"] = "*";
                }));

        Assert.AreEqual("Cors:AllowedOrigins must contain explicit origins, not '*'.", exception.Message);
    }

    [TestMethod]
    public async Task AMissingFirestoreProjectStopsTheApiFromStarting()
    {
        await using var unconfigured = BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"],
            builder => {
                ConfigureTurnstile(builder);
                builder.Configuration["Booking:Firestore:ProjectId"] = "";
            });

        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => unconfigured.StartAsync());

        StringAssert.Contains(exception.Message, "Booking:Firestore:ProjectId");
    }

    private static void ConfigureTurnstile(WebApplicationBuilder builder) => ManagementHost.Configure(builder);

    [TestMethod]
    public async Task EmailFailureReturnsSerialized503()
    {
        email.Accepted = false;
        using var response = await client.PostAsync("/bookings", new StringContent(
            "{\"submissionId\":\"3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b\",\"name\":\"Renter\",\"email\":\"renter@example.org\",\"building\":\"groot\",\"groupType\":\"family\",\"date\":\"2099-06-04\",\"dayparts\":[\"ochtend\"],\"guests\":10,\"turnstileToken\":\"token\"}",
            Encoding.UTF8, "application/json"));
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual(503, body.RootElement.GetProperty("error").GetProperty("status").GetInt32());
        Assert.AreEqual("unavailable", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual(1, email.Calls);
        Assert.IsFalse(firestore.Fields("booking-requests", SubmissionId)["teamNotified"]!["booleanValue"]!.GetValue<bool>(),
            "The booking stays stored, marked as not announced.");
    }
}

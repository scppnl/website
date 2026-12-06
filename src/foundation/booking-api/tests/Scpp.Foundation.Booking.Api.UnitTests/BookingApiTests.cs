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

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingApiTests
{
    private const string AllowedOrigin = "https://booking.example.org";
    private WebApplication app = null!;
    private HttpClient client = null!;
    private readonly SiteverifyStub verification = new();
    private readonly BookingEmailStub email = new();

    [TestInitialize]
    public async Task Start()
    {
        app = BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"],
            builder => {
                ConfigureTurnstile(builder);
                builder.Configuration["Cors:AllowedOrigins:0"] = AllowedOrigin;
                builder.Services.AddHttpClient<TurnstileVerifier>()
                    .ConfigurePrimaryHttpMessageHandler(() => verification);
                builder.Services.AddSingleton<IBookingEmailSender>(email);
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
    public async Task ValidBookingReturnsAnEmptyEnvelope()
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
            TurnstileToken = "fresh-token"
        };
        using var response = await client.PostAsJsonAsync("/bookings", request,
            BookingJsonContext.Default.BookingRequestDto);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual(JsonValueKind.Null, body.RootElement.GetProperty("data").ValueKind);
        Assert.AreEqual(JsonValueKind.Null, body.RootElement.GetProperty("error").ValueKind);
        Assert.AreEqual(response.Headers.GetValues("X-Trace-Id").Single(), body.RootElement.GetProperty("trace").GetProperty("traceId").GetString());
        Assert.AreEqual(1, email.Calls);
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
            new[] { "name", "email", "building", "groupType", "date", "dayparts", "guests", "turnstileToken" },
            error.GetProperty("fields").EnumerateObject().Select(field => field.Name).ToArray());
        Assert.AreEqual(0, verification.Calls);
        Assert.AreEqual(0, email.Calls);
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
            "{\"name\":\"Renter\",\"email\":\"renter@example.org\",\"building\":\"groot\",\"groupType\":\"family\",\"date\":\"2099-06-04\",\"dayparts\":[\"ochtend\"],\"guests\":10,\"turnstileToken\":\"token\"}",
            Encoding.UTF8, "application/json"));
        Assert.AreEqual(status, response.StatusCode);
        Assert.AreEqual("application/json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var error = body.RootElement.GetProperty("error");
        Assert.AreEqual((int)status, error.GetProperty("status").GetInt32());
        Assert.AreEqual(status == HttpStatusCode.Forbidden ? "verification-failed" : "unavailable", error.GetProperty("code").GetString());
        Assert.AreEqual(1, verification.Calls);
        Assert.AreEqual(0, email.Calls);
    }

    [TestMethod]
    public async Task FormerApiPrefixedRouteRemainsAbsent()
    {
        using var response = await client.PostAsJsonAsync("/api/bookings", new BookingRequestDto(),
            BookingJsonContext.Default.BookingRequestDto);
        Assert.AreEqual(HttpStatusCode.NotFound, response.StatusCode);
        Assert.AreEqual(0, verification.Calls);
    }

    [TestMethod]
    [DataRow("{", "application/json", HttpStatusCode.BadRequest)]
    [DataRow("hello", "text/plain", HttpStatusCode.UnsupportedMediaType)]
    public async Task InvalidRequestBodyIsRejected(string body, string contentType, HttpStatusCode status)
    {
        using var response = await client.PostAsync("/bookings",
            new StringContent(body, Encoding.UTF8, contentType));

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
        request.Headers.Add("Access-Control-Request-Headers", "content-type");
        using var response = await client.SendAsync(request);

        Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
        Assert.AreEqual(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.IsFalse(response.Headers.Contains("Access-Control-Allow-Credentials"));
        if (allowed)
        {
            Assert.AreEqual(origin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
            Assert.AreEqual("POST", response.Headers.GetValues("Access-Control-Allow-Methods").Single());
            Assert.AreEqual("Content-Type", response.Headers.GetValues("Access-Control-Allow-Headers").Single());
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

    private static void ConfigureTurnstile(WebApplicationBuilder builder)
    {
        builder.Configuration["BOOKING_TURNSTILE_SECRET_KEY"] = "test-secret";
        builder.Configuration["Turnstile:AllowedHostnames:0"] = "blokhutdewildert.nl";
        builder.Configuration["BookingEmail:From"] = "noreply@scpp.nl";
        builder.Configuration["BookingEmail:To"] = "verhuur@scpp.nl";
        builder.Configuration["BOOKING_GMAIL_OAUTH_JSON"] = "{\"client_id\":\"client\",\"client_secret\":\"secret\",\"refresh_token\":\"refresh\"}";
    }

    [TestMethod]
    public async Task EmailFailureReturnsSerialized503()
    {
        email.Accepted = false;
        using var response = await client.PostAsync("/bookings", new StringContent(
            "{\"name\":\"Renter\",\"email\":\"renter@example.org\",\"building\":\"groot\",\"groupType\":\"family\",\"date\":\"2099-06-04\",\"dayparts\":[\"ochtend\"],\"guests\":10,\"turnstileToken\":\"token\"}",
            Encoding.UTF8, "application/json"));
        Assert.AreEqual(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.AreEqual(503, body.RootElement.GetProperty("error").GetProperty("status").GetInt32());
        Assert.AreEqual("unavailable", body.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.AreEqual(1, email.Calls);
    }
}

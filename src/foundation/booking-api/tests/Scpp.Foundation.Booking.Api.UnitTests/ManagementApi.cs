using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Foundation.Booking.Api.WebKeys.Bold;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>The booking API on a loopback port, with Firestore, Gmail, Turnstile and the auth API's key set replaced.</summary>
internal sealed class ManagementApi : IAsyncDisposable
{
    internal const string Karin = "karin@scpp.nl";
    internal const string FirstId = "11111111-1111-4111-8111-111111111111";
    internal const string SecondId = "22222222-2222-4222-8222-222222222222";
    internal const string ThirdId = "33333333-3333-4333-8333-333333333333";

    private readonly WebApplication app;
    private readonly HttpClient client;

    private ManagementApi(WebApplication app, HttpClient client, FakeFirestore firestore, RenterEmailStub renter, BookingEmailStub team, LogCollector log)
    {
        this.app = app;
        this.client = client;
        Firestore = firestore;
        Renter = renter;
        Team = team;
        Log = log;
    }

    internal IServiceProvider Services => app.Services;

    internal FakeFirestore Firestore { get; }

    internal RenterEmailStub Renter { get; }

    internal BookingEmailStub Team { get; }

    internal LogCollector Log { get; }

    /// <summary>
    /// Starts the API. With <paramref name="webKeys"/> or <paramref name="bold"/> reservation WebKeys are on: the first replaces the
    /// provider, the second replaces Bold itself, under the real provider. <paramref name="budgets"/> replaces the time budgets.
    /// </summary>
    internal static async Task<ManagementApi> StartAsync(BookingWebKeyProviderStub? webKeys = null, BoldWebKeyStub? bold = null,
        WebKeyBudgets? budgets = null, WebKeyProtectionStub? protection = null)
    {
        var firestore = new FakeFirestore();
        var renter = new RenterEmailStub();
        var team = new BookingEmailStub();
        var log = new LogCollector();
        var app = BookingApi.Build(["--urls", "http://127.0.0.1:0", "--environment", "Testing"], builder => {
            ManagementHost.Configure(builder);
            if (webKeys is not null || bold is not null) {
                ManagementHost.ConfigureWebKeys(builder);
                builder.Services.AddSingleton<IWebKeyProtection>(protection ?? new WebKeyProtectionStub());
            }

            if (webKeys is not null) {
                builder.Services.AddSingleton<IBookingWebKeyProvider>(webKeys);
            }

            if (bold is not null) {
                builder.Services.AddHttpClient(BoldWebKeyEndpoints.Client).ConfigurePrimaryHttpMessageHandler(() => bold);
            }

            if (budgets is not null) {
                builder.Services.AddSingleton(budgets);
            }
            builder.Services.AddSingleton<Serilog.Core.ILogEventSink>(log);
            builder.Services.AddSingleton<IBookingEmailSender>(team);
            builder.Services.AddSingleton<IRenterEmailSender>(renter);
            builder.Services.AddHttpClient(FirestoreClients.Rest).ConfigurePrimaryHttpMessageHandler(() => firestore);
            builder.Services.AddHttpClient(FirestoreClients.Metadata).ConfigurePrimaryHttpMessageHandler(() => new MetadataServerStub());
            builder.Services.AddHttpClient<Verification.TurnstileVerifier>().ConfigurePrimaryHttpMessageHandler(() => new SiteverifyStub());
        });
        await app.StartAsync();
        return new(app, new HttpClient { BaseAddress = new Uri(app.Urls.Single()) }, firestore, renter, team, log);
    }

    public async ValueTask DisposeAsync()
    {
        client.Dispose();
        await app.DisposeAsync();
    }

    /// <summary>A reservation of the given status in Firestore, with the slots it holds when it is approved or completed.</summary>
    internal async Task<BookingRecord> SeedAsync(string id, BookingStatus status = BookingStatus.Requested, string date = "2099-06-04",
        string[]? dayparts = null, IReadOnlyList<BookingHistoryRecord>? history = null, string building = "groot",
        WebKeyRecord? webKey = null)
    {
        var day = DateOnly.Parse(date);
        var booking = new BookingRecord
        {
            Id = id,
            Status = status,
            Renter = new("Anne de Vries", "", "anne@example.org", ""),
            Building = building,
            GroupType = "family",
            Date = day,
            Dayparts = dayparts ?? ["ochtend"],
            Guests = 10,
            Remarks = "",
            SubmittedAt = DateTimeOffset.Parse("2026-12-01T10:00:00Z"),
            History = history ?? [new(BookingHistoryEvent.Submitted, DateTimeOffset.Parse("2026-12-01T10:00:00Z"))],
            TeamNotified = true,
            ExpiresAt = BookingRetention.ExpiresAt(day),
            WebKey = webKey,
        };
        var fields = JsonNode.Parse(await BookingDocumentWriter.ToContent(booking).ReadAsStringAsync())!["fields"]!.AsObject();
        if (webKey is not null) {
            // A new reservation is written without a key, so a stored key is added to the document as the API stores it.
            fields["webKey"] = new JsonObject { ["stringValue"] = JsonSerializer.Serialize(webKey, Serialization.BookingJsonContext.Default.WebKeyRecord) };
        }

        Firestore.Seed(BookingCollections.Bookings, id, fields);
        if (status is BookingStatus.Approved or BookingStatus.Completed) {
            foreach (var slot in BookingSlotRecord.For(booking)) {
                await SeedDocumentAsync(BookingCollections.Slots, slot.Id, SlotDocumentWriter.ToContent(slot));
            }
        }

        return booking;
    }

    /// <summary>The revision of a stored reservation, quoted as <c>If-Match</c> wants it.</summary>
    internal string Etag(string id) => $"\"{Firestore.UpdateTime(BookingCollections.Bookings, id)}\"";

    internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? json = null, string? token = null, string? ifMatch = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (json is not null) {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        if (token is not null) {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (ifMatch is not null) {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return await client.SendAsync(request);
    }

    /// <summary>A change as the manager Karin: her token, and the revision that is stored now unless another one is named.</summary>
    internal Task<HttpResponseMessage> ChangeAsync(HttpMethod method, string path, string json, string? id = null, string? ifMatch = null) =>
        SendAsync(method, path, json, TestTokens.Karin(), ifMatch ?? (id is null ? null : Etag(id)));

    internal Task<HttpResponseMessage> SetStatusAsync(string id, string status, string comment = "", bool notify = false, string? ifMatch = null) =>
        ChangeAsync(HttpMethod.Put, $"/bookings/{id}/status",
            $$"""{"status":"{{status}}","comment":"{{comment}}","notify":{{(notify ? "true" : "false")}}}""", id, ifMatch);

    internal static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return document.RootElement.Clone();
    }

    internal static async Task<JsonElement> DataAsync(HttpResponseMessage response) => (await ReadAsync(response)).GetProperty("data");

    internal static async Task<string> ErrorCodeAsync(HttpResponseMessage response) =>
        (await ReadAsync(response)).GetProperty("error").GetProperty("code").GetString()!;

    internal JsonObject Stored(string id) => Firestore.Fields(BookingCollections.Bookings, id);

    internal string StoredStatus(string id) => Stored(id)["status"]!["stringValue"]!.GetValue<string>();

    internal IReadOnlyList<string> SlotIds() => Firestore.Ids(BookingCollections.Slots);

    private async Task SeedDocumentAsync(string collection, string id, HttpContent content)
    {
        var fields = JsonNode.Parse(await content.ReadAsStringAsync())!["fields"]!.AsObject();
        Firestore.Seed(collection, id, (JsonObject)fields.DeepClone());
    }
}

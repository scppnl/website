using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Scpp.Foundation.Booking.Api.Endpoints;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Gmail;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Shared.Api.Hosting.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class BookingEndpointTests
{
    // Amsterdam is already on June 5 at this instant, while UTC is still on June 4.
    private static readonly TimeProvider Clock = new FixedClock(new DateTimeOffset(2027, 6, 4, 22, 30, 0, TimeSpan.Zero));

    [TestMethod]
    public void ValidRequestReturnsCreatedAndLogsBookingFieldsWithoutTheTokenOnce()
    {
        var logger = new RecordingLogger();
        var result = Post(Request(), logger);

        var created = (ApiResult<BookingCreatedDto>)result.Result;
        Assert.AreEqual(StatusCodes.Status201Created, created.StatusCode);
        Assert.AreEqual($"/bookings/{SubmissionId}", created.Location);
        Assert.AreEqual(SubmissionId, created.Data.Id);
        Assert.AreEqual(BookingStatus.Requested, created.Data.Status);
        Assert.HasCount(1, logger.Entries);
        Assert.AreEqual(LogLevel.Information, logger.Entries[0].Level);
        using var payload = JsonDocument.Parse(logger.Entries[0].Payload);
        var json = payload.RootElement;
        Assert.IsFalse(json.TryGetProperty("turnstileToken", out _));
        Assert.IsFalse(json.TryGetProperty("submissionId", out _));
        Assert.AreEqual(SubmissionId, json.GetProperty("bookingId").GetString());
        Assert.AreEqual("Test Renter", json.GetProperty("name").GetString());
        Assert.AreEqual("Test Organisation", json.GetProperty("organisation").GetString());
        Assert.AreEqual("renter@example.org", json.GetProperty("email").GetString());
        Assert.AreEqual("0123456789", json.GetProperty("phone").GetString());
        Assert.AreEqual("beide", json.GetProperty("building").GetString());
        Assert.AreEqual("family", json.GetProperty("groupType").GetString());
        Assert.AreEqual("2027-06-05", json.GetProperty("date").GetString());
        CollectionAssert.AreEqual(new[] { "ochtend", "middag" },
            json.GetProperty("dayparts").EnumerateArray().Select(part => part.GetString()).ToArray());
        Assert.AreEqual(30, json.GetProperty("guests").GetInt32());
        Assert.AreEqual("Booking test", json.GetProperty("remarks").GetString());
    }

    [TestMethod]
    public async Task RejectedAndUnavailableVerificationNeverLogsAReceiptAndReplayIsRejected()
    {
        var logger = new RecordingLogger();
        using var stub = new SiteverifyStub();
        using var client = new HttpClient(stub);
        var verifier = new TurnstileVerifier(client, new("test-secret", ["blokhutdewildert.nl"]));
        var email = new BookingEmailStub();
        var bookings = new FakeBookingStore();
        var slots = new FakeSlotReader();
        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>((await Endpoint(logger, verifier, email, bookings, slots).PostAsync(Request(), CancellationToken.None)).Result);
        Assert.HasCount(1, logger.Entries);
        logger.Entries.Clear();
        stub.Response = "{\"success\":false,\"error-codes\":[\"timeout-or-duplicate\"]}";
        var replay = await Endpoint(logger, verifier, email, bookings, slots).PostAsync(Request(SubmissionId2), CancellationToken.None);
        Assert.AreEqual(403, ((ApiErrorResult)replay.Result).StatusCode);
        stub.Response = "not-json";
        var unavailable = await Endpoint(logger, verifier, email, bookings, slots).PostAsync(Request(SubmissionId2), CancellationToken.None);
        Assert.AreEqual(503, ((ApiErrorResult)unavailable.Result).StatusCode);
        Assert.AreEqual("unavailable", ((ApiErrorResult)unavailable.Result).Error.Code);
        Assert.AreEqual("verification-failed", ((ApiErrorResult)replay.Result).Error.Code);
        Assert.IsEmpty(logger.Entries);
        Assert.AreEqual(1, email.Calls);
        Assert.HasCount(1, bookings.Bookings, "Nothing is stored for a booking that failed verification.");
    }

    [TestMethod]
    public void MissingRequiredFieldsReturnFieldErrorsWithoutLogging()
    {
        var logger = new RecordingLogger();
        var result = Post(new BookingRequestDto(), logger);

        Assert.IsInstanceOfType<ApiErrorResult>(result.Result);
        var problem = (ApiErrorResult)result.Result;
        Assert.AreEqual(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.AreEqual("validation-failed", problem.Error.Code);
        CollectionAssert.AreEquivalent(new[] { "name", "email", "building", "groupType", "date", "dayparts", "guests", "turnstileToken", "submissionId" },
            problem.Error.Fields!.Keys.ToArray());
        Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    [DataRow("name", " ")]
    [DataRow("name", null)]
    [DataRow("email", "invalid")]
    [DataRow("email", "")]
    [DataRow("email", null)]
    [DataRow("building", "unknown")]
    [DataRow("building", "GROOT")]
    [DataRow("building", null)]
    [DataRow("groupType", "unknown")]
    [DataRow("groupType", null)]
    [DataRow("submissionId", null)]
    [DataRow("submissionId", "")]
    [DataRow("submissionId", "not-a-uuid")]
    [DataRow("submissionId", "3F2B8C1E-5A4D-4E6F-9B7A-0C1D2E3F4A5B")]
    [DataRow("submissionId", "3f2b8c1e5a4d4e6f9b7a0c1d2e3f4a5b")]
    [DataRow("submissionId", "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b\n")]
    [DataRow("submissionId", "../booking-requests/3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a")]
    public void InvalidTextFieldIsRejectedWithoutLogging(string field, string? value)
    {
        var fields = JsonSerializer.SerializeToNode(Request(), BookingJsonContext.Default.BookingRequestDto)!;
        fields[field] = value;
        var request = fields.Deserialize(BookingJsonContext.Default.BookingRequestDto)!;
        AssertInvalid(request, field);
    }

    [TestMethod]
    public void EmptyNullUnknownAndDuplicateDaypartsAreRejected()
    {
        foreach (var parts in new string[]?[] { [], null, ["night"], ["ochtend", "ochtend"], [null!] })
        {
            var fields = JsonSerializer.SerializeToNode(Request(), BookingJsonContext.Default.BookingRequestDto)!;
            fields["dayparts"] = JsonSerializer.SerializeToNode(parts, BookingJsonContext.Default.StringArray);
            AssertInvalid(fields.Deserialize(BookingJsonContext.Default.BookingRequestDto)!, "dayparts");
        }
    }

    [TestMethod]
    [DataRow("ochtend", "avond")]
    [DataRow("avond", "ochtend")]
    public void DaypartsWithAGapAreRejected(params string[] parts) => AssertInvalid(Request(dayparts: parts), "dayparts");

    [TestMethod]
    [DataRow("ochtend")]
    [DataRow("middag")]
    [DataRow("avond")]
    [DataRow("ochtend", "middag")]
    [DataRow("avond", "middag")]
    [DataRow("middag", "avond")]
    [DataRow("avond", "middag", "ochtend")]
    public void ConsecutiveDaypartsAreAccepted(params string[] parts) =>
        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>(Post(Request(dayparts: parts), new RecordingLogger()).Result);

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(66)]
    public void GuestsOutsideCapacityAreRejected(int guests) => AssertInvalid(Request(guests: guests), "guests");

    [TestMethod]
    [DataRow(1)]
    [DataRow(65)]
    public void GuestBoundariesAndOptionalContactFieldsAreAccepted(int guests)
    {
        var request = new BookingRequestDto
        {
            Name = "Test", Email = "test@example.org", Building = "terrein", GroupType = "other",
            TurnstileToken = "token", SubmissionId = SubmissionId,
            Date = new DateOnly(2027, 6, 5), Dayparts = ["avond"], Guests = guests,
        };
        Assert.IsEmpty(new BookingRequestValidator(Clock).Validate(request));
    }

    [TestMethod]
    [DataRow("name", 200)]
    [DataRow("organisation", 200)]
    [DataRow("phone", 50)]
    [DataRow("remarks", 2000)]
    public void TextAtItsLimitIsAcceptedAndOneCharacterMoreIsRefused(string field, int limit)
    {
        var fields = JsonSerializer.SerializeToNode(Request(), BookingJsonContext.Default.BookingRequestDto)!;
        fields[field] = new string('a', limit);
        Assert.IsEmpty(new BookingRequestValidator(Clock).Validate(fields.Deserialize(BookingJsonContext.Default.BookingRequestDto)!));

        fields[field] = new string('a', limit + 1);
        AssertInvalid(fields.Deserialize(BookingJsonContext.Default.BookingRequestDto)!, field);
    }

    [TestMethod]
    public void SurroundingSpacesCountTowardsTheLimitBecauseTheTextIsStoredUntrimmed() =>
        AssertInvalid(Request(name: new string('a', 200) + " "), "name");

    [TestMethod]
    public void AnEmailAddressAtItsLimitIsAcceptedAndOneCharacterMoreIsRefused()
    {
        Assert.IsEmpty(new BookingRequestValidator(Clock).Validate(Request(email: EmailOfLength(254))));
        AssertInvalid(Request(email: EmailOfLength(255)), "email");
    }

    private static string EmailOfLength(int length) => "renter@" + new string('a', length - "renter@.org".Length) + ".org";

    [TestMethod]
    public void DateUsesTheVenueCalendarAndAcceptsTodayAndFutureDates()
    {
        AssertInvalid(Request(date: new DateOnly(2027, 6, 4)), "date");
        var validator = new BookingRequestValidator(Clock);
        Assert.IsEmpty(validator.Validate(Request(date: new DateOnly(2027, 6, 5))));
        Assert.IsEmpty(validator.Validate(Request(date: new DateOnly(2027, 6, 6))));
    }

    [TestMethod]
    public void TheLastSupportedDateIsStoredAndTheNextDayIsRefusedBeforeVerificationAndStorage()
    {
        var logger = new RecordingLogger();
        var bookings = new FakeBookingStore();
        var slots = new FakeSlotReader();

        var last = Post(Request(date: new DateOnly(9999, 9, 30)), logger, new BookingEmailStub(), bookings, slots);
        var created = bookings.CreateCalls;
        var next = Post(Request(SubmissionId2, date: new DateOnly(9999, 10, 1)), logger, new BookingEmailStub(), bookings, slots);

        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>(last.Result);
        Assert.AreEqual(1, created);
        var refused = (ApiErrorResult)next.Result;
        Assert.AreEqual(StatusCodes.Status400BadRequest, refused.Error.Status);
        CollectionAssert.AreEqual(new[] { "date" }, refused.Error.Fields!.Keys.ToArray());
        Assert.AreEqual(created, bookings.CreateCalls);
    }

    [TestMethod]
    [DataRow("groot", "family")]
    [DataRow("klein", "school")]
    [DataRow("beide", "business")]
    [DataRow("terrein", "other")]
    public void SupportedChoicesAreAccepted(string building, string groupType)
    {
        var fields = JsonSerializer.SerializeToNode(Request(), BookingJsonContext.Default.BookingRequestDto)!;
        fields["building"] = building;
        fields["groupType"] = groupType;
        Assert.IsEmpty(new BookingRequestValidator(Clock).Validate(fields.Deserialize(BookingJsonContext.Default.BookingRequestDto)!));
    }

    private static void AssertInvalid(BookingRequestDto request, string field)
    {
        var logger = new RecordingLogger();
        var result = Post(request, logger);
        Assert.IsInstanceOfType<ApiErrorResult>(result.Result);
        CollectionAssert.AreEqual(new[] { field }, ((ApiErrorResult)result.Result).Error.Fields!.Keys.ToArray());
        Assert.IsEmpty(logger.Entries);
    }

    [TestMethod]
    public async Task EmailFailureNeverLogsSuccessfulReceiptAndKeepsTheBookingUnannounced()
    {
        var logger = new RecordingLogger();
        using var client = new HttpClient(new SiteverifyStub());
        var sender = new BookingEmailStub { Accepted = false };
        var bookings = new FakeBookingStore();
        var result = await Endpoint(logger, new TurnstileVerifier(client, new("secret", ["blokhutdewildert.nl"])), sender, bookings, new FakeSlotReader())
            .PostAsync(Request(), CancellationToken.None);
        Assert.AreEqual(503, ((ApiErrorResult)result.Result).StatusCode);
        Assert.AreEqual(1, sender.Calls);
        Assert.IsEmpty(logger.Entries);
        Assert.IsFalse(bookings.Bookings[SubmissionId].Booking.TeamNotified, "The stored booking says the team was not told.");
    }

    [TestMethod]
    public async Task ASlowMailIsNotJoinedByASecondRequestForTheSameBooking()
    {
        var logger = new RecordingLogger();
        var email = new BookingEmailStub { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var bookings = new FakeBookingStore();
        var first = Run(Request(), logger, email, bookings);
        await WaitUntilAsync(() => email.Calls == 1);

        var second = await Run(Request(), logger, email, bookings);

        Assert.AreEqual(503, ((ApiErrorResult)second.Result).StatusCode, "A retry is told to come back while the mail is being sent.");
        Assert.AreEqual(1, email.Calls, "Gmail was called once.");
        Assert.IsEmpty(logger.Entries);
        Assert.IsNotNull(bookings.Bookings[SubmissionId].Booking.NotificationClaimedAt);

        email.Gate.SetResult();
        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>((await first).Result);
        Assert.AreEqual(1, email.Calls);
        Assert.HasCount(1, logger.Entries, "One stored booking, one receipt.");
        var booking = bookings.Bookings[SubmissionId].Booking;
        Assert.IsTrue(booking.TeamNotified);
        Assert.IsNull(booking.NotificationClaimedAt, "The claim goes with the mark.");
    }

    [TestMethod]
    public async Task OfTwoRequestsThatReadTheSameVersionOnlyOneSendsTheMail()
    {
        var email = new BookingEmailStub();
        var bookings = new FakeBookingStore();
        var stored = (await bookings.CreateAsync(BookingRecords.From(Request(), Clock.GetUtcNow()), CancellationToken.None)).Stored;

        var winner = await bookings.ClaimNotificationAsync(stored, Clock.GetUtcNow(), CancellationToken.None);
        var loser = await bookings.ClaimNotificationAsync(stored, Clock.GetUtcNow(), CancellationToken.None);

        Assert.IsNotNull(winner);
        Assert.IsNull(loser);
        Assert.AreEqual(0, email.Calls);
    }

    [TestMethod]
    public async Task AFailedMailReleasesTheClaimSoTheRetryCanSendItAtOnce()
    {
        var logger = new RecordingLogger();
        var email = new BookingEmailStub { Accepted = false };
        var bookings = new FakeBookingStore();

        var failed = await Run(Request(), logger, email, bookings);
        Assert.AreEqual(503, ((ApiErrorResult)failed.Result).StatusCode);
        Assert.IsNull(bookings.Bookings[SubmissionId].Booking.NotificationClaimedAt);
        Assert.AreEqual(SubmissionId, email.LastBookingId, "The mail links to the stored reservation.");

        email.Accepted = true;
        var retried = await Run(Request(), logger, email, bookings);

        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>(retried.Result);
        Assert.AreEqual(2, email.Calls);
        Assert.AreEqual(SubmissionId, ((ApiResult<BookingCreatedDto>)retried.Result).Data.Id);
        Assert.AreEqual(SubmissionId, email.LastBookingId, "The retry links to the same reservation.");
        Assert.HasCount(1, logger.Entries);
        Assert.IsTrue(bookings.Bookings[SubmissionId].Booking.TeamNotified);
    }

    [TestMethod]
    public async Task AClaimThatWasNotReleasedBlocksARetryUntilItsLeaseRunsOut()
    {
        var email = new BookingEmailStub();
        var bookings = new FakeBookingStore();
        var now = Clock.GetUtcNow();
        var stored = (await bookings.CreateAsync(BookingRecords.From(Request(), now), CancellationToken.None)).Stored;
        bookings.Bookings[SubmissionId] = stored with { Booking = stored.Booking with { NotificationClaimedAt = now.AddSeconds(-30) } };

        var tooSoon = await Run(Request(), email: email, bookings: bookings);
        Assert.AreEqual(503, ((ApiErrorResult)tooSoon.Result).StatusCode);
        Assert.AreEqual(0, email.Calls);

        bookings.Bookings[SubmissionId] = stored with { Booking = stored.Booking with { NotificationClaimedAt = now - BookingNotification.ClaimLease - TimeSpan.FromSeconds(1) } };
        var afterwards = await Run(Request(), email: email, bookings: bookings);

        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>(afterwards.Result);
        Assert.AreEqual(1, email.Calls, "An abandoned claim is taken over.");
    }

    [TestMethod]
    public async Task ABookingThatCannotBeClaimedSendsNoMailAndAnswers503()
    {
        var email = new BookingEmailStub();
        var bookings = new FakeBookingStore { FailToClaim = true };
        var logger = new RecordingLogger();

        var result = await Run(Request(), logger, email, bookings);

        Assert.AreEqual(503, ((ApiErrorResult)result.Result).StatusCode);
        Assert.AreEqual(0, email.Calls);
        Assert.IsEmpty(logger.Entries);
        Assert.IsFalse(bookings.Bookings[SubmissionId].Booking.TeamNotified);
    }

    [TestMethod]
    public async Task AClaimThatCannotBeReleasedStillAnswersWithTheMailFailure()
    {
        var email = new BookingEmailStub { Accepted = false };
        var bookings = new FakeBookingStore { FailToRelease = true };
        var logger = new RecordingLogger();

        var result = await Run(Request(), logger, email, bookings);

        Assert.AreEqual(503, ((ApiErrorResult)result.Result).StatusCode);
        Assert.IsNotNull(bookings.Bookings[SubmissionId].Booking.NotificationClaimedAt, "The lease releases it later.");
        Assert.IsTrue(logger.Problems.Any(problem => problem.Level == LogLevel.Warning), "The failure to release is logged.");
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 500 && !condition(); attempt++) {
            await Task.Delay(10);
        }

        Assert.IsTrue(condition(), "The condition was not met in time.");
    }

    [TestMethod]
    public async Task DisconnectAfterSendStartsStillRecordsTheAcceptedBookingOnce()
    {
        var receiptLogger = new RecordingLogger();
        using var cancellation = new CancellationTokenSource();
        using var gmail = new GmailHttpStub();
        gmail.Respond = async (request, token) => {
            if (request.RequestUri!.Host == "oauth2.googleapis.com") {
                return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(gmail.OAuthResponse) };
            }

            cancellation.Cancel();
            await Task.Yield();
            Assert.IsFalse(token.IsCancellationRequested, "Client disconnect must not cancel an in-flight email.");
            return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(gmail.GmailResponse) };
        };
        var settings = new BookingEmailSettings("noreply@scpp.nl", "verhuur@scpp.nl", new(ManagementHost.ManageUrl),
            new() { ClientId = "client", ClientSecret = "secret", RefreshToken = "refresh" });
        using var tokens = new GmailTokenProvider(gmail, settings.Credentials, Clock);
        using var gmailClient = gmail.CreateClient("");
        var sender = new GmailBookingEmailSender(new GmailSender(gmailClient, tokens), settings, Clock, NullLogger<GmailBookingEmailSender>.Instance);
        using var verificationClient = new HttpClient(new SiteverifyStub());
        var bookings = new FakeBookingStore();
        var result = await Endpoint(receiptLogger, new TurnstileVerifier(verificationClient, new("secret", ["blokhutdewildert.nl"])), sender, bookings, new FakeSlotReader())
            .PostAsync(Request(), cancellation.Token);
        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>(result.Result);
        Assert.HasCount(1, receiptLogger.Entries);
        Assert.IsTrue(bookings.Bookings[SubmissionId].Booking.TeamNotified, "A disconnect after the mail was accepted still marks the booking.");
        Assert.HasCount(2, gmail.Requests);
    }

    [TestMethod]
    public async Task TheBookingIsStoredAsRequestedAndMarkedAfterTheMailIsAccepted()
    {
        var bookings = new FakeBookingStore();
        var request = Request();
        var result = await Run(request, bookings: bookings);

        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>(result.Result);
        var booking = bookings.Bookings[SubmissionId].Booking;
        Assert.AreEqual(BookingStatus.Requested, booking.Status);
        Assert.AreEqual(BookingSource.Form, booking.Source);
        Assert.AreEqual(new BookingRenter("Test Renter", "Test Organisation", "renter@example.org", "0123456789"), booking.Renter);
        Assert.AreEqual("beide", booking.Building);
        Assert.AreEqual("family", booking.GroupType);
        Assert.AreEqual(new DateOnly(2027, 6, 5), booking.Date);
        CollectionAssert.AreEqual(new[] { "ochtend", "middag" }, booking.Dayparts.ToArray());
        Assert.AreEqual(30, booking.Guests);
        Assert.AreEqual("Booking test", booking.Remarks);
        Assert.AreEqual(Clock.GetUtcNow(), booking.SubmittedAt);
        CollectionAssert.AreEqual(new[] { BookingHistoryEvent.Submitted }, booking.History.Select(entry => entry.Event).ToArray());
        Assert.IsTrue(booking.TeamNotified);
        Assert.AreEqual(BookingRetention.ExpiresAt(new DateOnly(2027, 6, 5)), booking.ExpiresAt);
    }

    [TestMethod]
    public async Task DaypartsAreStoredInDayOrderWhateverOrderTheFormSent()
    {
        var bookings = new FakeBookingStore();
        await Run(Request(dayparts: ["avond", "middag"]), bookings: bookings);

        CollectionAssert.AreEqual(new[] { "middag", "avond" }, bookings.Bookings[SubmissionId].Booking.Dayparts.ToArray());
    }

    [TestMethod]
    public async Task OptionalAnswersAreStoredAsEmptyText()
    {
        var bookings = new FakeBookingStore();
        await Run(Request(organisation: null, phone: null, remarks: null), bookings: bookings);

        var booking = bookings.Bookings[SubmissionId].Booking;
        Assert.AreEqual(new BookingRenter("Test Renter", "", "renter@example.org", ""), booking.Renter);
        Assert.AreEqual("", booking.Remarks);
    }

    [TestMethod]
    public async Task NothingIsStoredOrMailedWhenVerificationFailsOrASlotIsTaken()
    {
        var bookings = new FakeBookingStore();
        var email = new BookingEmailStub();
        var slots = new FakeSlotReader();
        using var stub = new SiteverifyStub { Response = "{\"success\":false}" };
        using var client = new HttpClient(stub);
        var verifier = new TurnstileVerifier(client, new("secret", ["blokhutdewildert.nl"]));
        await Endpoint(new RecordingLogger(), verifier, email, bookings, slots).PostAsync(Request(), CancellationToken.None);
        Assert.AreEqual(0, slots.Calls, "Slots are only read after Turnstile accepted the token.");

        slots.Taken.Add(new(new DateOnly(2027, 6, 5), "middag"));
        await Run(Request(), email: email, bookings: bookings, slots: slots);

        Assert.AreEqual(0, bookings.CreateCalls);
        Assert.AreEqual(0, email.Calls);
    }

    [TestMethod]
    public async Task ATakenDaypartIsRefusedWithTheDaypartsThatAreTaken()
    {
        var slots = new FakeSlotReader();
        slots.Taken.Add(new(new DateOnly(2027, 6, 5), "middag"));
        slots.Taken.Add(new(new DateOnly(2027, 6, 5), "ochtend"));
        slots.Taken.Add(new(new DateOnly(2027, 6, 5), "avond"));

        var result = await Run(Request(dayparts: ["middag", "ochtend"]), slots: slots);

        var error = (ApiErrorResult)result.Result;
        Assert.AreEqual(409, error.StatusCode);
        Assert.AreEqual("slot-unavailable", error.Error.Code);
        CollectionAssert.AreEqual(new[] { "ochtend", "middag" }, error.Error.Fields!["dayparts"], "Only the chosen dayparts are named, in day order.");
    }

    [TestMethod]
    public async Task ATakenDaypartThatWasNotChosenDoesNotStandInTheWay()
    {
        var slots = new FakeSlotReader();
        slots.Taken.Add(new(new DateOnly(2027, 6, 5), "avond"));
        slots.Taken.Add(new(new DateOnly(2027, 6, 6), "ochtend"));
        var bookings = new FakeBookingStore();

        var result = await Run(Request(), bookings: bookings, slots: slots);

        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>(result.Result);
        Assert.HasCount(1, bookings.Bookings);
    }

    [TestMethod]
    public async Task SlotsThatCannotBeReadAnswer503AndStoreNothing()
    {
        var bookings = new FakeBookingStore();
        var email = new BookingEmailStub();
        var logger = new RecordingLogger();

        var result = await Run(Request(), logger, email, bookings, new FakeSlotReader { Fail = true });

        Assert.AreEqual(503, ((ApiErrorResult)result.Result).StatusCode);
        Assert.AreEqual(0, bookings.CreateCalls);
        Assert.AreEqual(0, email.Calls);
        Assert.HasCount(1, logger.Problems);
        Assert.AreEqual(LogLevel.Error, logger.Problems[0].Level);
        Assert.DoesNotContain("renter@example.org", logger.Problems[0].Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task AStorageFailureAnswers503AndMailsNobody()
    {
        var bookings = new FakeBookingStore { FailToCreate = true };
        var email = new BookingEmailStub();
        var logger = new RecordingLogger();

        var result = await Run(Request(), logger, email, bookings);

        Assert.AreEqual(503, ((ApiErrorResult)result.Result).StatusCode);
        Assert.AreEqual("unavailable", ((ApiErrorResult)result.Result).Error.Code);
        Assert.AreEqual(0, email.Calls);
        Assert.IsEmpty(logger.Entries);
        Assert.HasCount(1, logger.Problems);
        Assert.AreEqual("Booking could not be stored: network", logger.Problems[0].Message);
    }

    [TestMethod]
    public async Task ARetryAfterAFailedMailMailsAgainWithoutASecondBooking()
    {
        var bookings = new FakeBookingStore();
        var email = new BookingEmailStub { Accepted = false };
        var logger = new RecordingLogger();
        var first = await Run(Request(), logger, email, bookings);
        Assert.AreEqual(503, ((ApiErrorResult)first.Result).StatusCode);

        email.Accepted = true;
        var retry = await Run(Request(), logger, email, bookings);

        var created = (ApiResult<BookingCreatedDto>)retry.Result;
        Assert.AreEqual(SubmissionId, created.Data.Id);
        Assert.HasCount(1, bookings.Bookings);
        Assert.IsTrue(bookings.Bookings[SubmissionId].Booking.TeamNotified);
        Assert.AreEqual(2, email.Calls);
        Assert.HasCount(1, logger.Entries, "The receipt is logged once, when the mail was accepted.");
    }

    [TestMethod]
    public async Task ARetryAfterAnAcceptedMailAnswersTheSameWithoutAnotherMailOrReceipt()
    {
        var bookings = new FakeBookingStore();
        var email = new BookingEmailStub();
        var logger = new RecordingLogger();
        var first = (ApiResult<BookingCreatedDto>)(await Run(Request(), logger, email, bookings)).Result;

        var retry = (ApiResult<BookingCreatedDto>)(await Run(Request(), logger, email, bookings)).Result;

        Assert.AreEqual(StatusCodes.Status201Created, retry.StatusCode);
        Assert.AreEqual(first.Data.Id, retry.Data.Id);
        Assert.AreEqual(first.Location, retry.Location);
        Assert.AreEqual(1, email.Calls);
        Assert.HasCount(1, logger.Entries);
        Assert.HasCount(1, bookings.Bookings);
    }

    [TestMethod]
    public async Task ASubmissionIdUsedForAnotherBookingIsAConflictAndMailsNobody()
    {
        var bookings = new FakeBookingStore();
        var email = new BookingEmailStub();
        await Run(Request(), email: email, bookings: bookings);

        foreach (var other in new[] {
            Request(name: "Someone Else"), Request(guests: 12), Request(dayparts: ["ochtend"]),
            Request(date: new DateOnly(2027, 6, 6)), Request(remarks: "Other"), Request(email: "other@example.org"),
        }) {
            var result = await Run(other, email: email, bookings: bookings);

            var error = (ApiErrorResult)result.Result;
            Assert.AreEqual(409, error.StatusCode);
            Assert.AreEqual("submission-conflict", error.Error.Code);
        }

        Assert.AreEqual(1, email.Calls);
        Assert.AreEqual("Test Renter", bookings.Bookings[SubmissionId].Booking.Renter.Name, "The stored booking is untouched.");
    }

    [TestMethod]
    public async Task AFailureToMarkTheBookingStillAnswersCreatedBecauseTheMailIsOut()
    {
        var bookings = new FakeBookingStore { FailToMark = true };
        var logger = new RecordingLogger();

        var result = await Run(Request(), logger, bookings: bookings);

        Assert.IsInstanceOfType<ApiResult<BookingCreatedDto>>(result.Result);
        Assert.HasCount(1, logger.Entries);
        Assert.HasCount(1, logger.Problems);
        Assert.AreEqual(LogLevel.Warning, logger.Problems[0].Level);
    }

    private static async Task<Results<ApiResult<BookingCreatedDto>, ApiErrorResult>> Run(
        BookingRequestDto request, RecordingLogger? logger = null, BookingEmailStub? email = null, FakeBookingStore? bookings = null, FakeSlotReader? slots = null)
    {
        using var client = new HttpClient(new SiteverifyStub());
        var verifier = new TurnstileVerifier(client, new("test-secret", ["blokhutdewildert.nl"]));
        return await Endpoint(logger ?? new RecordingLogger(), verifier, email ?? new BookingEmailStub(), bookings ?? new FakeBookingStore(), slots ?? new FakeSlotReader())
            .PostAsync(request, CancellationToken.None);
    }

    private const string SubmissionId = "3f2b8c1e-5a4d-4e6f-9b7a-0c1d2e3f4a5b";
    private const string SubmissionId2 = "9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d";

    private static BookingRequestDto Request(
        string submissionId = SubmissionId, int guests = 30, DateOnly? date = null, string name = "Test Renter",
        string? organisation = "Test Organisation", string email = "renter@example.org", string? phone = "0123456789",
        string[]? dayparts = null, string? remarks = "Booking test") => new()
    {
        TurnstileToken = "token", SubmissionId = submissionId,
        Name = name, Organisation = organisation, Email = email,
        Phone = phone, Building = "beide", GroupType = "family",
        Date = date ?? new DateOnly(2027, 6, 5), Guests = guests,
        Dayparts = dayparts ?? ["ochtend", "middag"], Remarks = remarks,
    };

    private static BookingEndpoint Endpoint(RecordingLogger logger, TurnstileVerifier verifier, IBookingEmailSender email, IBookingStore bookings, ISlotReader slots) =>
        new(new BookingRequestValidator(Clock), logger, verifier, email, bookings, slots, Clock);

    private static Results<ApiResult<BookingCreatedDto>, ApiErrorResult> Post(BookingRequestDto request, RecordingLogger logger) =>
        Post(request, logger, new BookingEmailStub(), new FakeBookingStore(), new FakeSlotReader());

    private static Results<ApiResult<BookingCreatedDto>, ApiErrorResult> Post(
        BookingRequestDto request, RecordingLogger logger, BookingEmailStub email, FakeBookingStore bookings, FakeSlotReader slots)
    {
        using var client = new HttpClient(new SiteverifyStub());
        var verifier = new TurnstileVerifier(client, new("test-secret", ["blokhutdewildert.nl"]));
        return Endpoint(logger, verifier, email, bookings, slots).PostAsync(request, CancellationToken.None).GetAwaiter().GetResult();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class RecordingLogger : ILogger<BookingEndpoint>
    {
        internal List<(LogLevel Level, string Payload)> Entries { get; } = [];
        internal List<(LogLevel Level, string Message)> Problems { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var fields = (IEnumerable<KeyValuePair<string, object?>>)(object)state!;
            if (fields.FirstOrDefault(field => field.Key == "BookingRequest").Value is string payload) {
                Entries.Add((logLevel, payload));
            } else {
                Problems.Add((logLevel, formatter(state, exception)));
            }
        }
    }
}

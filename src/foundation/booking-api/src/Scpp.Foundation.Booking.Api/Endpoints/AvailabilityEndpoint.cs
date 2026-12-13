using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Hosting.Results;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.Endpoints;

internal sealed class AvailabilityEndpoint(ISlotReader slots, ILogger<AvailabilityEndpoint> logger)
{
    /// <summary>The longest range one call may ask for, both ends included.</summary>
    internal const int MaxDays = 92;

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// <c>GET /bookings/availability?from=yyyy-MM-dd&amp;to=yyyy-MM-dd</c>: 200 with the dayparts that are held in the range, 400
    /// for a range that is missing, malformed, backwards or longer than <see cref="MaxDays"/> days, or 503 when they could not be
    /// read. Anonymous, read-only and never cached. It never answers with a booking id, renter, building or status.
    /// </summary>
    internal async Task<Results<ApiResult<BookingAvailabilityDto>, ApiErrorResult>> GetAsync(
        string? from, string? to, HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (Validate(from, to) is { } errors) {
            return ApiResults.Validation(errors);
        }

        var first = Parse(from);
        var last = Parse(to);
        try {
            var taken = await slots.TakenAsync(first, last, cancellationToken);
            logger.LogInformation("Availability read for {DayCount} days: {TakenCount} dayparts taken", last.DayNumber - first.DayNumber + 1, taken.Count);
            return ApiResults.Ok(new BookingAvailabilityDto
            {
                From = first,
                To = last,
                Taken = [.. taken.Select(slot => new TakenDaypartDto { Date = slot.Date, Daypart = slot.Daypart })],
            }, BookingJsonContext.Default.ApiResponseBookingAvailabilityDto);
        } catch (FirestoreException exception) {
            logger.LogError(exception, "Availability could not be read: {FailureCategory}", exception.Category);
            return ApiResults.Unavailable("Availability could not be read. Please try again.");
        }
    }

    private static IReadOnlyDictionary<string, string[]>? Validate(string? from, string? to)
    {
        var errors = new Dictionary<string, string[]>();
        var fromValid = TryParse(from, out var first);
        var toValid = TryParse(to, out var last);
        if (!fromValid) {
            errors["from"] = ["Give the first day as yyyy-MM-dd."];
        }

        if (!toValid) {
            errors["to"] = ["Give the last day as yyyy-MM-dd."];
        } else if (fromValid && RangeProblem(first, last) is { } problem) {
            errors["to"] = [problem];
        }

        return errors.Count == 0 ? null : errors;
    }

    private static string? RangeProblem(DateOnly first, DateOnly last)
    {
        if (last < first) {
            return "The last day cannot be before the first day.";
        }

        return last.DayNumber - first.DayNumber + 1 > MaxDays ? $"Ask for at most {MaxDays} days at a time." : null;
    }

    private static DateOnly Parse(string? value) => DateOnly.ParseExact(value!, DateFormat, CultureInfo.InvariantCulture);

    private static bool TryParse(string? value, out DateOnly date) =>
        DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}

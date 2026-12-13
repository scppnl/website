using System.Globalization;
using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Access.Api.Endpoints;

/// <summary>The times in which the clubhouse is rented. Every signed-in member may read them, because they need them to pick a period.</summary>
internal sealed class BlockedPeriodsEndpoint(BlockedPeriodReader reader, ILogger<BlockedPeriodsEndpoint> logger)
{
    /// <summary>The most days from the first day of a range to its last: two years and one day, the furthest end an access request may have.</summary>
    internal const int MaxDays = 2 * 365 + 1;

    /// <summary>
    /// The first and the last day that can be asked for. Whatever lies outside is no time anyone rents or asks access for, and a day
    /// near the end of what a date can hold has no day (or hour of margin) beyond it for the query to widen to.
    /// </summary>
    internal static readonly DateOnly Earliest = new(2000, 1, 1);

    internal static readonly DateOnly Latest = new(2999, 12, 31);

    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>
    /// <c>GET /access/blocked-periods?from=yyyy-MM-dd&amp;to=yyyy-MM-dd</c>: 200 with the blocked periods that overlap those days
    /// (both included, as days in Amsterdam), 400 for dates that are missing, not dates, outside 2000-01-01 to 2999-12-31, in the wrong
    /// order or too far apart, or
    /// 503 when the reservations could not be read. The periods carry only their start and end.
    /// </summary>
    internal async Task<Results<ApiResult<BlockedPeriodsDto>, ApiErrorResult>> GetAsync(string? from, string? to, CancellationToken cancellationToken)
    {
        var (range, errors) = ReadRange(from, to);
        if (range is null) {
            return ApiResults.Validation(errors);
        }

        try {
            var periods = await reader.ReadAsync(range.Start, range.End, null, cancellationToken);
            logger.LogInformation("Listed {PeriodCount} blocked periods", periods.Count);
            return ApiResults.Ok(
                new BlockedPeriodsDto { Periods = [.. periods.Select(period => new BlockedPeriodDto { Start = period.Start, End = period.End })] },
                AccessJsonContext.Default.ApiResponseBlockedPeriodsDto);
        } catch (GoogleUnavailableException exception) {
            logger.LogError(exception, "Blocked periods could not be read: {FailureCategory}", exception.Category);
            return ReservationProblems.Unavailable();
        }
    }

    /// <summary>The range the query names, or what is wrong with it per field.</summary>
    private static (DayRange? Range, Dictionary<string, string[]> Errors) ReadRange(string? from, string? to)
    {
        var errors = new Dictionary<string, string[]>();
        var first = Supported(ParseDay(from, "from", errors), "from", errors);
        var last = Supported(ParseDay(to, "to", errors), "to", errors);
        if (first is null || last is null) {
            return (null, errors);
        }

        if (last < first) {
            errors["to"] = ["The end of the range cannot be before its start."];
            return (null, errors);
        }

        if (last.Value.DayNumber - first.Value.DayNumber > MaxDays) {
            errors["to"] = ["The range can be two years and one day at most."];
            return (null, errors);
        }

        return (new DayRange(first.Value, last.Value), errors);
    }

    private static DateOnly? ParseDay(string? value, string name, Dictionary<string, string[]> errors)
    {
        if (DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) {
            return day;
        }

        errors[name] = [$"Give a date as {DateFormat}."];
        return null;
    }

    private static DateOnly? Supported(DateOnly? day, string name, Dictionary<string, string[]> errors)
    {
        if (day is { } value && (value < Earliest || value > Latest)) {
            errors[name] = [$"Give a date from {Earliest.ToString(DateFormat, CultureInfo.InvariantCulture)} to {Latest.ToString(DateFormat, CultureInfo.InvariantCulture)}."];
            return null;
        }

        return day;
    }
}

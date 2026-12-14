using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Hosting.Results;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>The error answers of the management routes, so every route says the same thing for the same problem.</summary>
internal static class ManagementResults
{
    internal const string StoreFailedMessage = "The reservation could not be stored. Please try again.";

    /// <summary>The <c>If-Match</c> rules; the version in the header is the quoted <c>revision</c> the API handed out.</summary>
    internal static string? RevisionOf(string? ifMatch)
    {
        var value = ifMatch?.Trim();
        return value is { Length: > 2 } && value[0] == '"' && value[^1] == '"' && value.IndexOf('"', 1) == value.Length - 1
            ? value[1..^1]
            : null;
    }

    internal static ApiErrorResult PreconditionRequired() =>
        ApiResults.Error(StatusCodes.Status428PreconditionRequired, BookingErrorCodes.PreconditionRequired,
            "Send the revision of the reservation you saw in the If-Match header.");

    internal static ApiErrorResult Stale() =>
        ApiResults.Error(StatusCodes.Status412PreconditionFailed, BookingErrorCodes.PreconditionFailed,
            "The reservation was changed by someone else since you loaded it. Reload it and try again.");

    internal static ApiErrorResult SlotTaken(IReadOnlyList<string> dayparts) =>
        ApiResults.Error(StatusCodes.Status409Conflict, BookingErrorCodes.SlotTaken,
            "One or more of the dayparts are held by another reservation.", new Dictionary<string, string[]> { ["dayparts"] = [.. dayparts] });

    internal static ApiErrorResult SubmissionConflict() =>
        ApiResults.Error(StatusCodes.Status409Conflict, BookingErrorCodes.SubmissionConflict,
            "A reservation with this submission id exists already, with other details.");

    internal static ApiErrorResult TransitionNotAllowed(BookingStatus from, BookingStatus to) =>
        ApiResults.Error(StatusCodes.Status409Conflict, BookingErrorCodes.TransitionNotAllowed,
            $"A reservation cannot move from {Name(from)} to {Name(to)}.");

    /// <summary>The answer for a change that did not go through; null when it did.</summary>
    internal static ApiErrorResult? Problem(BookingChangeResult result) => result.Outcome switch
    {
        BookingChangeOutcome.NotFound => ApiResults.NotFound("Reservation not found."),
        BookingChangeOutcome.Stale => Stale(),
        BookingChangeOutcome.SlotTaken => SlotTaken(result.Dayparts),
        _ => null,
    };

    internal static ApiErrorResult WebKeyBusy() =>
        ApiResults.Error(StatusCodes.Status409Conflict, "web-key-busy", "The WebKey is being processed. Try again shortly.");

    private static string Name(BookingStatus status) => status.ToString().ToLowerInvariant();
}

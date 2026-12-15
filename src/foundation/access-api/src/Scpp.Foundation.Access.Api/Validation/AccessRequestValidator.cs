using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Validation;

/// <summary>The rules the request form shows, enforced here as well because the API is open to every signed-in user.</summary>
internal sealed class AccessRequestValidator(TimeProvider clock)
{
    internal const int ReasonMinLength = 10;
    internal const int ReasonMaxLength = 500;

    /// <summary>The form checks the start against the clock when the member presses the button, so a request may arrive a little late.</summary>
    internal static readonly TimeSpan StartGrace = TimeSpan.FromMinutes(5);

    /// <summary>A request can ask for a period at most this far ahead; it keeps the retention date well inside the supported range.</summary>
    internal static readonly TimeSpan MaxAhead = TimeSpan.FromDays(2 * 365);

    internal IReadOnlyDictionary<string, string[]> Validate(SubmitAccessRequestDto request)
    {
        var errors = new Dictionary<string, string[]>();
        var now = clock.GetUtcNow();

        if (request.Locks is not { Count: > 0 } || request.Locks.Distinct().Count() != request.Locks.Count) {
            errors["locks"] = ["Choose at least one lock, each only once."];
        }

        if (request.Start < now - StartGrace) {
            errors["start"] = ["The start cannot be in the past."];
        }

        if (request.End > now + MaxAhead) {
            errors["end"] = ["The end cannot be more than two years ahead."];
        }

        if (request.End <= request.Start) {
            errors["end"] = ["The end must be after the start."];
        }

        AddAmbiguousTimeErrors(request, errors);
        AddCategoryErrors(request, errors);

        if (request.Reason?.Trim().Length is not (>= ReasonMinLength and <= ReasonMaxLength)) {
            errors["reason"] = [$"Give a reason of {ReasonMinLength} to {ReasonMaxLength} characters."];
        }

        return errors;
    }

    private static void AddCategoryErrors(SubmitAccessRequestDto request, Dictionary<string, string[]> errors)
    {
        if (request.Category is not { } category || !Enum.IsDefined(category)) {
            errors["category"] = ["Choose an access request category."];
            return;
        }

        var start = TimeZoneInfo.ConvertTime(request.Start, VenueTime.Zone);
        if (category == AccessRequestCategory.RegularMeeting && start.DayOfWeek != DayOfWeek.Saturday) {
            errors.TryAdd("start", ["A regular meeting must take place on a Saturday."]);
        }

        if (category != AccessRequestCategory.Camp && request.End > request.Start) {
            // Access ends at the exclusive boundary. Ending at midnight leaves the next day untouched.
            var lastAccess = TimeZoneInfo.ConvertTime(request.End.ToUniversalTime().AddTicks(-1), VenueTime.Zone);
            if (start.Date != lastAccess.Date) {
                errors.TryAdd("end", ["Only camps can run across more than one calendar day."]);
            }
        }
    }

    /// <summary>Bold takes local times, so a start or end in the hour that occurs twice when summer time ends cannot be sent.</summary>
    private static void AddAmbiguousTimeErrors(SubmitAccessRequestDto request, Dictionary<string, string[]> errors)
    {
        if (VenueTime.Zone.IsAmbiguousTime(request.Start)) {
            errors["start"] = ["That time occurs twice that day when summer time ends; choose another start."];
        }

        if (VenueTime.Zone.IsAmbiguousTime(request.End)) {
            errors["end"] = ["That time occurs twice that day when summer time ends; choose another end."];
        }
    }
}

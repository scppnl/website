using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api.Validation;

internal sealed partial class BookingRequestValidator(TimeProvider clock)
{
    private static readonly HashSet<string> Buildings = ["groot", "klein", "beide", "terrein"];
    private static readonly HashSet<string> GroupTypes = ["family", "school", "business", "other"];
    private static readonly HashSet<string> Dayparts = ["ochtend", "middag", "avond"];

    internal IReadOnlyDictionary<string, string[]> Validate(BookingRequestDto request)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.TurnstileToken) || request.TurnstileToken.Length > 2048) {
            errors["turnstileToken"] = ["A current security verification token is required (at most 2,048 characters)."];
        }

        if (request.SubmissionId is null || !SubmissionIdPattern().IsMatch(request.SubmissionId)) {
            errors["submissionId"] = ["A submission id (a lowercase UUID) is required."];
        }

        if (string.IsNullOrWhiteSpace(request.Name)) {
            errors["name"] = ["Name is required."];
        }

        if (!MailboxAddress.IsValid(request.Email) || !new EmailAddressAttribute().IsValid(request.Email)) {
            errors["email"] = ["A valid email address is required."];
        }

        if (request.Building is null || !Buildings.Contains(request.Building)) {
            errors["building"] = ["Choose a supported building."];
        }

        if (request.GroupType is null || !GroupTypes.Contains(request.GroupType)) {
            errors["groupType"] = ["Choose a supported group type."];
        }

        ValidateBooking(request, errors);
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, string[]>(errors);
    }

    private void ValidateBooking(BookingRequestDto request, Dictionary<string, string[]> errors)
    {
        var today = VenueTime.DayOf(clock.GetUtcNow());
        if (request.Date < today) {
            errors["date"] = ["Choose today or a future date."];
        }

        if (request.Date > BookingRetention.LastSupportedDay) {
            errors["date"] = [$"Choose a date up to {BookingRetention.LastSupportedDay.ToString(BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture)}."];
        }

        if (request.Dayparts is not { Length: > 0 } ||
            request.Dayparts.Any(part => part is null || !Dayparts.Contains(part)) ||
            request.Dayparts.Distinct(StringComparer.Ordinal).Count() != request.Dayparts.Length) {
            errors["dayparts"] = ["Choose at least one supported daypart without duplicates."];
        }

        if (request.Guests is < 1 or > 45) {
            errors["guests"] = ["Guests must be between 1 and 45."];
        }
    }

    [GeneratedRegex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$")]
    private static partial Regex SubmissionIdPattern();
}

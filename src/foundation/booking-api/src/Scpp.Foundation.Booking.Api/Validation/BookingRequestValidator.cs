using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Scpp.Foundation.Booking.Api.Dayparts;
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

        if (request.Status is not null) {
            errors["status"] = ["Only a manager can choose the status."];
        }

        Details(new(request.Name, request.Email, request.Building, request.GroupType, request.Date, request.Dayparts, request.Guests)
            { Organisation = request.Organisation, Phone = request.Phone, Remarks = request.Remarks }, null, errors);
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, string[]>(errors);
    }

    internal IReadOnlyDictionary<string, string[]> ValidateAdded(BookingRequestDto request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request.Status is not (null or BookingStatus.Requested or BookingStatus.Approved)) {
            errors["status"] = ["A reservation is added as requested or approved."];
        }

        if (request.SubmissionId is not null && !SubmissionIdPattern().IsMatch(request.SubmissionId)) {
            errors["submissionId"] = ["A submission id must be a lowercase UUID."];
        }

        Details(new(request.Name, request.Email, request.Building, request.GroupType, request.Date, request.Dayparts, request.Guests)
            { Organisation = request.Organisation, Phone = request.Phone, Remarks = request.Remarks }, null, errors);
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, string[]>(errors);
    }

    /// <summary>Its own date stays valid when it is unchanged, so a reservation in the past can still be corrected.</summary>
    internal IReadOnlyDictionary<string, string[]> ValidateEdit(BookingEditDto edit, DateOnly currentDate)
    {
        var errors = new Dictionary<string, string[]>();
        Details(new(edit.Name, edit.Email, edit.Building, edit.GroupType, edit.Date, edit.Dayparts, edit.Guests)
            { Organisation = edit.Organisation, Phone = edit.Phone, Remarks = edit.Remarks }, currentDate, errors);
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, string[]>(errors);
    }

    private void Details(BookingDetails details, DateOnly? keptDate, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(details.Name)) {
            errors["name"] = ["Name is required."];
        }

        if (!MailboxAddress.IsValid(details.Email) || !new EmailAddressAttribute().IsValid(details.Email)) {
            errors["email"] = ["A valid email address is required."];
        }

        if (details.Building is null || !Buildings.Contains(details.Building)) {
            errors["building"] = ["Choose a supported building."];
        }

        if (details.GroupType is null || !GroupTypes.Contains(details.GroupType)) {
            errors["groupType"] = ["Choose a supported group type."];
        }

        Lengths(details, errors);
        ValidateBooking(details, keptDate, errors);
    }

    /// <summary>The text is counted as received, because it is stored untrimmed.</summary>
    private static void Lengths(BookingDetails details, Dictionary<string, string[]> errors)
    {
        AtMost(details.Name, BookingLimits.NameLength, "name", "Name", errors);
        AtMost(details.Organisation, BookingLimits.OrganisationLength, "organisation", "Organisation", errors);
        AtMost(details.Phone, BookingLimits.PhoneLength, "phone", "Phone number", errors);
        AtMost(details.Remarks, BookingLimits.RemarksLength, "remarks", "Remarks", errors);
    }

    private static void AtMost(string? value, int length, string field, string label, Dictionary<string, string[]> errors)
    {
        if (value?.Length > length) {
            errors[field] = [$"{label} must be at most {length} characters."];
        }
    }

    private void ValidateBooking(BookingDetails details, DateOnly? keptDate, Dictionary<string, string[]> errors)
    {
        var today = VenueTime.DayOf(clock.GetUtcNow());
        if (details.Date < today && details.Date != keptDate) {
            errors["date"] = ["Choose today or a future date."];
        }

        if (details.Date > BookingRetention.LastSupportedDay) {
            errors["date"] = [$"Choose a date up to {BookingRetention.LastSupportedDay.ToString(BookingDocumentWriter.DateFormat, CultureInfo.InvariantCulture)}."];
        }

        if (DaypartsError(details.Dayparts) is { } daypartsError) {
            errors["dayparts"] = [daypartsError];
        }

        if (details.Guests is < 1 or > 65) {
            errors["guests"] = ["Guests must be between 1 and 65."];
        }
    }

    private static string? DaypartsError(string?[]? dayparts)
    {
        if (dayparts is not { Length: > 0 } ||
            dayparts.Any(part => part is null || !Dayparts.Contains(part)) ||
            dayparts.Distinct(StringComparer.Ordinal).Count() != dayparts.Length) {
            return "Choose at least one supported daypart without duplicates.";
        }

        return HasGap(dayparts!) ? "Choose consecutive dayparts: morning and evening without the afternoon is not allowed." : null;
    }

    /// <summary>A reservation is one unbroken window, which is what a single WebKey can open.</summary>
    private static bool HasGap(string?[] dayparts)
    {
        var order = dayparts.Select(part => DaypartCatalog.OrderOf(part!)).ToArray();
        return order.Max() - order.Min() + 1 != order.Length;
    }

    [GeneratedRegex(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\z")]
    private static partial Regex SubmissionIdPattern();
}

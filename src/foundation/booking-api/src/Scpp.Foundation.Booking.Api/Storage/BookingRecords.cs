using Scpp.Foundation.Booking.Api.Dayparts;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Storage;

internal static class BookingRecords
{
    /// <summary>
    /// The booking a validated form submission makes: <c>requested</c>, with the dayparts in day order, optional answers as empty
    /// text, and <c>expiresAt</c> three months after the booking's date. The request must have passed the validator.
    /// </summary>
    internal static BookingRecord From(BookingRequestDto request, DateTimeOffset now)
    {
        // Seconds are plenty, and the stored and returned values then agree to the digit.
        var submittedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        return new BookingRecord
        {
            Id = request.SubmissionId!,
            Renter = new(request.Name!, request.Organisation ?? "", request.Email!, request.Phone ?? ""),
            Building = request.Building!,
            GroupType = request.GroupType!,
            Date = request.Date,
            Dayparts = [.. request.Dayparts!.OrderBy(DaypartCatalog.OrderOf)],
            Guests = request.Guests,
            Remarks = request.Remarks ?? "",
            SubmittedAt = submittedAt,
            History = [new BookingHistoryRecord(BookingHistoryEvent.Submitted, submittedAt)],
            ExpiresAt = BookingRetention.ExpiresAt(request.Date),
        };
    }

    /// <summary>
    /// The reservation a manager adds by hand: stored under <paramref name="id"/>, <c>manager</c> as its source, and the status it
    /// starts with. The rental team needs no mail for it. The request must have passed <c>ValidateAdded</c>.
    /// </summary>
    internal static BookingRecord Added(BookingRequestDto request, string id, BookingStatus status, string by, DateTimeOffset now)
    {
        var addedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        return From(request, now) with
        {
            Id = id,
            Status = status,
            Source = BookingSource.Manager,
            History = [new BookingHistoryRecord(BookingHistoryEvent.Added, addedAt) { By = by, To = status }],
            TeamNotified = true,
        };
    }

    /// <summary>The booking with the details of an edit in place of its own; its status, history and retention are left to the caller.</summary>
    internal static BookingRecord Edited(BookingRecord booking, BookingEditDto edit) => booking with
    {
        Renter = new(edit.Name!, edit.Organisation ?? "", edit.Email!, edit.Phone ?? ""),
        Building = edit.Building!,
        GroupType = edit.GroupType!,
        Date = edit.Date,
        Dayparts = [.. edit.Dayparts!.OrderBy(DaypartCatalog.OrderOf)],
        Guests = edit.Guests,
        Remarks = edit.Remarks ?? "",
    };
}

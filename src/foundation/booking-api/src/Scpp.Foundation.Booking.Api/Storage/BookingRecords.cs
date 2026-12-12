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
}

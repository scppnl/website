namespace Scpp.Foundation.Booking.Contracts;

public sealed class BookingStatusUpdateDto
{
    public BookingStatus? Status { get; init; }

    public string? Comment { get; init; } = "";

    public bool Notify { get; init; }
}

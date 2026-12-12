namespace Scpp.Foundation.Booking.Contracts;

/// <summary>What <c>PUT /bookings/{id}/status</c> asks for: the status the booking gets, which also undoes the latest change.</summary>
public sealed class BookingStatusUpdateDto
{
    public BookingStatus? Status { get; init; }

    /// <summary>Optional, at most 1000 characters; it goes in the history and, with <see cref="Notify"/>, in the mail.</summary>
    public string? Comment { get; init; } = "";

    /// <summary>Mail the renter about this change.</summary>
    public bool Notify { get; init; }
}

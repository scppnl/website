namespace Scpp.Foundation.Booking.Contracts;

/// <summary>What <c>POST /bookings</c> answers with: the stored booking, without anything the renter sent.</summary>
public sealed class BookingCreatedDto
{
    /// <summary>The booking's id: the <c>submissionId</c> of the request.</summary>
    public required string Id { get; init; }

    public required BookingStatus Status { get; init; }
}

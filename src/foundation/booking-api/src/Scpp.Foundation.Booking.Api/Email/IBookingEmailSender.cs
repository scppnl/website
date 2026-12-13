using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Email;

internal interface IBookingEmailSender
{
    /// <summary>Mails the rental team about the request, linking to the reservation <paramref name="bookingId"/> it was stored as.</summary>
    Task<bool> SendAsync(BookingRequestDto request, string bookingId, CancellationToken cancellationToken);
}

using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.Email;

internal interface IBookingEmailSender
{
    Task<bool> SendAsync(BookingRequestDto request, string bookingId, CancellationToken cancellationToken);
}

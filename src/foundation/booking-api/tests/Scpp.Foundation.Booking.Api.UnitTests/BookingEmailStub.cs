using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal sealed class BookingEmailStub : IBookingEmailSender
{
    internal int Calls { get; private set; }
    internal bool Accepted { get; set; } = true;

    internal TaskCompletionSource? Gate { get; set; }

    internal string? LastBookingId { get; private set; }

    public async Task<bool> SendAsync(BookingRequestDto request, string bookingId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        LastBookingId = bookingId;
        if (Gate is not null) {
            await Gate.Task;
        }

        return Accepted;
    }
}

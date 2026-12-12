using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal sealed class BookingEmailStub : IBookingEmailSender
{
    internal int Calls { get; private set; }
    internal bool Accepted { get; set; } = true;

    /// <summary>When set, the mail is not answered until the source completes: a slow Gmail.</summary>
    internal TaskCompletionSource? Gate { get; set; }

    public async Task<bool> SendAsync(BookingRequestDto request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        if (Gate is not null) {
            await Gate.Task;
        }

        return Accepted;
    }
}

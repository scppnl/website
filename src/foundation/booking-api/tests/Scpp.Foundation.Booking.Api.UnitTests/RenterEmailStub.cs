using Scpp.Foundation.Booking.Api.Email;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal sealed class RenterEmailStub : IRenterEmailSender
{
    internal List<RenterEmail> Sent { get; } = [];

    internal bool Accepted { get; set; } = true;

    internal Func<Task>? WaitBeforeSending { get; set; }

    public async Task<bool> SendAsync(RenterEmail email, CancellationToken cancellationToken)
    {
        Sent.Add(email);
        if (WaitBeforeSending is { } wait) {
            await wait().WaitAsync(cancellationToken);
        }

        return Accepted;
    }
}

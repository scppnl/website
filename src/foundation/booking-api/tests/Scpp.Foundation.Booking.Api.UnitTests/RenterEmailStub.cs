using Scpp.Foundation.Booking.Api.Email;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal sealed class RenterEmailStub : IRenterEmailSender
{
    internal List<RenterEmail> Sent { get; } = [];

    internal bool Accepted { get; set; } = true;

    public Task<bool> SendAsync(RenterEmail email, CancellationToken cancellationToken)
    {
        Sent.Add(email);
        return Task.FromResult(Accepted);
    }
}

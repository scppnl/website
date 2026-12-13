using Scpp.Foundation.Booking.Api.Email;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>Takes the mails to renters and keeps them, in place of Gmail.</summary>
internal sealed class RenterEmailStub : IRenterEmailSender
{
    internal List<RenterEmail> Sent { get; } = [];

    /// <summary>Whether Gmail accepts the mail.</summary>
    internal bool Accepted { get; set; } = true;

    public Task<bool> SendAsync(RenterEmail email, CancellationToken cancellationToken)
    {
        Sent.Add(email);
        return Task.FromResult(Accepted);
    }
}

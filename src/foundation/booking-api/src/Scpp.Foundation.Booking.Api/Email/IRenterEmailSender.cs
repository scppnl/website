namespace Scpp.Foundation.Booking.Api.Email;

internal interface IRenterEmailSender
{
    /// <summary>Nothing is thrown for a failure: the change is stored already.</summary>
    Task<bool> SendAsync(RenterEmail email, CancellationToken cancellationToken);
}

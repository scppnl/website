namespace Scpp.Foundation.Booking.Api.Email;

/// <summary>Mails the renter about a change of their reservation, once, when a manager asks for it.</summary>
internal interface IRenterEmailSender
{
    /// <summary>True when Gmail accepted the mail. Nothing is thrown for a failure: the change is stored already.</summary>
    Task<bool> SendAsync(RenterEmail email, CancellationToken cancellationToken);
}

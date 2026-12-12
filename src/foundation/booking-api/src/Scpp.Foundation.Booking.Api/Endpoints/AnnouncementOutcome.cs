namespace Scpp.Foundation.Booking.Api.Endpoints;

/// <summary>How telling the rental team about a stored booking went.</summary>
internal enum AnnouncementOutcome
{
    /// <summary>The mail was accepted, now or by an earlier request.</summary>
    Announced,

    /// <summary>Another request holds the claim on the mail: it is being sent, and its outcome is not known yet.</summary>
    InProgress,

    /// <summary>Gmail did not accept the mail; the claim is released, so a retry may send it.</summary>
    MailFailed,

    /// <summary>The claim could not be written or read.</summary>
    StoreFailed,
}

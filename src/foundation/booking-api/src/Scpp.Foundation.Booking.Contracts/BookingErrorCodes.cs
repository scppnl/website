namespace Scpp.Foundation.Booking.Contracts;

/// <summary>The <c>error.code</c>s of the booking API, next to the shared ones such as <c>validation-failed</c> and <c>unavailable</c>.</summary>
public static class BookingErrorCodes
{
    /// <summary>409: a chosen daypart is held by an approved or completed booking. <c>error.fields.dayparts</c> names them.</summary>
    public const string SlotUnavailable = "slot-unavailable";

    /// <summary>409: the <c>submissionId</c> was used for a different booking.</summary>
    public const string SubmissionConflict = "submission-conflict";
}

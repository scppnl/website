namespace Scpp.Foundation.Booking.Contracts;

/// <summary>The <c>error.code</c>s of the booking API, next to the shared ones such as <c>validation-failed</c> and <c>unavailable</c>.</summary>
public static class BookingErrorCodes
{
    /// <summary>409: a chosen daypart is held by an approved or completed booking. <c>error.fields.dayparts</c> names them.</summary>
    public const string SlotUnavailable = "slot-unavailable";

    /// <summary>409: the <c>submissionId</c> was used for a different booking.</summary>
    public const string SubmissionConflict = "submission-conflict";

    /// <summary>409 for a manager: the change would take a daypart that another booking holds. <c>error.fields.dayparts</c> names them.</summary>
    public const string SlotTaken = "slot-taken";

    /// <summary>409 for a manager: the booking cannot move from its status to the requested one.</summary>
    public const string TransitionNotAllowed = "transition-not-allowed";

    /// <summary>428: a change without the <c>If-Match</c> header that names the revision the manager saw.</summary>
    public const string PreconditionRequired = "precondition-required";

    /// <summary>412: the booking changed since the manager saw it.</summary>
    public const string PreconditionFailed = "precondition-failed";
}

namespace Scpp.Foundation.Booking.Contracts;

public static class BookingErrorCodes
{
    public const string SlotUnavailable = "slot-unavailable";

    public const string SubmissionConflict = "submission-conflict";

    public const string SlotTaken = "slot-taken";

    public const string TransitionNotAllowed = "transition-not-allowed";

    public const string PreconditionRequired = "precondition-required";

    public const string PreconditionFailed = "precondition-failed";
}

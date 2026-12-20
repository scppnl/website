namespace Scpp.Foundation.Booking.Api.Management;

internal enum BookingChangeOutcome
{
    Changed,

    NotFound,

    Stale,

    SlotTaken,

    AlreadyExists,
}

namespace Scpp.Foundation.Booking.Api.Management;

internal enum BookingChangeOutcome
{
    /// <summary>The change is stored.</summary>
    Changed,

    /// <summary>The booking does not exist (any more).</summary>
    NotFound,

    /// <summary>The booking changed since the manager saw it.</summary>
    Stale,

    /// <summary>The change would take dayparts that another booking holds.</summary>
    SlotTaken,
}

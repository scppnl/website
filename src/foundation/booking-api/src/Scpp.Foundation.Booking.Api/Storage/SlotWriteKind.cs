namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>What a booking's change does to one slot document.</summary>
internal enum SlotWriteKind
{
    /// <summary>The daypart is free: a new slot, which must not exist yet.</summary>
    Create,

    /// <summary>The slot is there but no longer counts (it ran out, or it still names this booking): written over, if it is still the version that was read.</summary>
    Replace,

    /// <summary>The booking lets the daypart go: the slot is deleted, if it is still the version that was read.</summary>
    Delete,
}

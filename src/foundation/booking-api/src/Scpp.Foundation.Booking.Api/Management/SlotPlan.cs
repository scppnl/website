using Scpp.Foundation.Booking.Api.Storage;

namespace Scpp.Foundation.Booking.Api.Management;

/// <summary>What a change of a booking does to the slots.</summary>
/// <param name="Writes">The slots to create, write over and delete.</param>
/// <param name="Taken">The dayparts the booking wants that another booking holds; nothing can be stored then.</param>
internal sealed record SlotPlan(IReadOnlyList<SlotWrite> Writes, IReadOnlyList<string> Taken);

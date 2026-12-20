using Scpp.Foundation.Booking.Api.Storage;

namespace Scpp.Foundation.Booking.Api.Management;

internal sealed record SlotPlan(IReadOnlyList<SlotWrite> Writes, IReadOnlyList<string> Taken);

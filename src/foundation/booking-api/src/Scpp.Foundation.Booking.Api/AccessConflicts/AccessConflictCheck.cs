using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

internal sealed class AccessConflictCheck
{
    internal static readonly AccessConflictCheck None = new(new Dictionary<string, IReadOnlyList<AccessConflictDto>>(), new HashSet<string>());

    private readonly Dictionary<string, IReadOnlyList<AccessConflictDto>> conflicts;
    private readonly HashSet<string> unavailable;

    internal AccessConflictCheck(Dictionary<string, IReadOnlyList<AccessConflictDto>> conflicts, HashSet<string> unavailable)
    {
        this.conflicts = conflicts;
        this.unavailable = unavailable;
    }

    internal IReadOnlyList<AccessConflictDto>? For(string bookingId) => conflicts.GetValueOrDefault(bookingId);

    internal bool IsUnavailable(string bookingId) => unavailable.Contains(bookingId);
}

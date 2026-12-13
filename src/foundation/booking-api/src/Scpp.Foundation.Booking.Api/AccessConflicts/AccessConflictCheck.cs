using Scpp.Foundation.Booking.Contracts;

namespace Scpp.Foundation.Booking.Api.AccessConflicts;

/// <summary>What one look at the access requests found, for the reservations of one answer.</summary>
internal sealed class AccessConflictCheck
{
    /// <summary>Nothing to report: no reservation of the answer could conflict, so the access requests were not even read.</summary>
    internal static readonly AccessConflictCheck None = new(new Dictionary<string, IReadOnlyList<AccessConflictDto>>(), new HashSet<string>());

    private readonly Dictionary<string, IReadOnlyList<AccessConflictDto>> conflicts;
    private readonly HashSet<string> unavailable;

    internal AccessConflictCheck(Dictionary<string, IReadOnlyList<AccessConflictDto>> conflicts, HashSet<string> unavailable)
    {
        this.conflicts = conflicts;
        this.unavailable = unavailable;
    }

    /// <summary>The conflicts of a reservation; null when there are none, or when the check could not be done (see <see cref="IsUnavailable"/>).</summary>
    internal IReadOnlyList<AccessConflictDto>? For(string bookingId) => conflicts.GetValueOrDefault(bookingId);

    /// <summary>True when the reservation could have conflicts but the access requests could not be read.</summary>
    internal bool IsUnavailable(string bookingId) => unavailable.Contains(bookingId);
}

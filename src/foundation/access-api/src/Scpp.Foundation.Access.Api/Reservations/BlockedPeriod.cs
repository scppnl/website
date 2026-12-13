namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>A time in which no access can be requested. It starts at <see cref="Start"/> and ends just before <see cref="End"/>.</summary>
/// <param name="Start">When the period starts.</param>
/// <param name="End">When the period ends.</param>
/// <param name="BookingIds">The ids of the reservations whose dayparts make up the period, in order and without duplicates. Not part of what every member may see.</param>
internal sealed record BlockedPeriod(DateTimeOffset Start, DateTimeOffset End, IReadOnlyList<string> BookingIds)
{
    /// <summary>True when the period from <paramref name="start"/> to <paramref name="end"/> shares time with this one. Ending exactly where this one starts, or starting where it ends, does not.</summary>
    internal bool Overlaps(DateTimeOffset start, DateTimeOffset end) => start < End && Start < end;

    /// <summary>Two periods are the same when they have the same times and the same reservations, whatever list holds the ids.</summary>
    public bool Equals(BlockedPeriod? other) =>
        other is not null && Start == other.Start && End == other.End && BookingIds.SequenceEqual(other.BookingIds, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Start, End, BookingIds.Count);
}

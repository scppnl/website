namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>The reservation ids are not part of what every member may see.</summary>
internal sealed record BlockedPeriod(DateTimeOffset Start, DateTimeOffset End, IReadOnlyList<string> BookingIds)
{
    internal bool Overlaps(DateTimeOffset start, DateTimeOffset end) => start < End && Start < end;

    public bool Equals(BlockedPeriod? other) =>
        other is not null && Start == other.Start && End == other.End && BookingIds.SequenceEqual(other.BookingIds, StringComparer.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Start, End, BookingIds.Count);
}

namespace Scpp.Foundation.Booking.Api.Dayparts;

/// <summary>The dayparts, in day order. The slot documents and the availability route use this order.</summary>
internal static class DaypartCatalog
{
    internal static readonly IReadOnlyList<Daypart> All =
    [
        new("ochtend", new TimeOnly(8, 0), new TimeOnly(12, 0)),
        new("middag", new TimeOnly(12, 0), new TimeOnly(17, 0)),
        new("avond", new TimeOnly(17, 0), new TimeOnly(22, 0)),
    ];

    /// <summary>The daypart with this wire name, strictly; null for anything else.</summary>
    internal static Daypart? Find(string? name) => All.FirstOrDefault(part => string.Equals(part.Name, name, StringComparison.Ordinal));

    /// <summary>Where a daypart comes in the day: 0 for ochtend. A name that is not a daypart comes last.</summary>
    internal static int OrderOf(string name)
    {
        var index = All.ToList().FindIndex(part => part.Name == name);
        return index < 0 ? All.Count : index;
    }
}

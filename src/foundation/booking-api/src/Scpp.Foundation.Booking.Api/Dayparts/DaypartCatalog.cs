namespace Scpp.Foundation.Booking.Api.Dayparts;

/// <summary>The slot documents and the availability route use this order.</summary>
internal static class DaypartCatalog
{
    internal static readonly IReadOnlyList<Daypart> All =
    [
        new("ochtend", new TimeOnly(8, 0), new TimeOnly(12, 0)),
        new("middag", new TimeOnly(12, 0), new TimeOnly(17, 0)),
        new("avond", new TimeOnly(17, 0), new TimeOnly(22, 0)),
    ];

    internal static Daypart? Find(string? name) => All.FirstOrDefault(part => string.Equals(part.Name, name, StringComparison.Ordinal));

    internal static int OrderOf(string name)
    {
        var index = All.ToList().FindIndex(part => part.Name == name);
        return index < 0 ? All.Count : index;
    }
}

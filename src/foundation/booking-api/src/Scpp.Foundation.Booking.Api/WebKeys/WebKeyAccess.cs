using Scpp.Foundation.Booking.Api.Dayparts;
using Scpp.Foundation.Booking.Api.Storage;

namespace Scpp.Foundation.Booking.Api.WebKeys;

internal static class WebKeyAccess
{
    internal static IReadOnlyList<string> Doors(string building) => building switch
    {
        "groot" => ["large-front-door"],
        "klein" => ["small-front-door"],
        "beide" => ["large-front-door", "small-front-door"],
        _ => [],
    };

    internal static IReadOnlyList<WebKeyPeriod> Periods(BookingRecord booking)
    {
        var periods = new List<WebKeyPeriod>();
        foreach (var part in DaypartCatalog.All.Where(part => booking.Dayparts.Contains(part.Name))) {
            var start = part.StartOn(booking.Date);
            var end = part.EndOn(booking.Date);
            if (periods.Count > 0 && periods[^1].End == start) {
                periods[^1] = periods[^1] with { End = end };
            } else {
                periods.Add(new(start, end));
            }
        }

        return periods;
    }

    internal static bool Changed(BookingRecord before, BookingRecord after) =>
        before.Building != after.Building || before.Date != after.Date ||
        !before.Dayparts.SequenceEqual(after.Dayparts) ||
        !string.Equals(before.Renter.Email, after.Renter.Email, StringComparison.OrdinalIgnoreCase) ||
        before.Renter.Name != after.Renter.Name || before.Renter.Organisation != after.Renter.Organisation;
}

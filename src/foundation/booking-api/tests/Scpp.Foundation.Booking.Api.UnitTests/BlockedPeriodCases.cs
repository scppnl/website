// This file is identical in the tests of the access API and of the booking API. Both calculate what a reservation keeps members
// out of (its dayparts with an hour on each side, joined where they meet), the access API from slot documents and the booking API
// from the dayparts of a reservation, and both must agree on these cases. Change both copies together.

/// <summary>The blocked periods that the dayparts of one day give, as local times in Amsterdam (<c>yyyy-MM-ddTHH:mm</c>).</summary>
internal sealed record BlockedPeriodCase(string Name, string Date, string[] Dayparts, (string Start, string End)[] Expected);

/// <summary>Whether a period of access shares time with what the dayparts of one day keep members out of.</summary>
internal sealed record OverlapCase(string Name, string Date, string[] Dayparts, string Start, string End, bool Overlaps);

internal static class BlockedPeriodCases
{
    internal static readonly BlockedPeriodCase[] Periods =
    [
        new("ochtend", "2026-12-28", ["ochtend"], [("2026-12-28T07:00", "2026-12-28T13:00")]),
        new("middag", "2026-12-28", ["middag"], [("2026-12-28T11:00", "2026-12-28T18:00")]),
        new("avond", "2026-12-28", ["avond"], [("2026-12-28T16:00", "2026-12-28T23:00")]),
        new("ochtend and middag join up", "2026-12-28", ["ochtend", "middag"], [("2026-12-28T07:00", "2026-12-28T18:00")]),
        new("middag and avond join up", "2026-12-28", ["middag", "avond"], [("2026-12-28T11:00", "2026-12-28T23:00")]),
        new("ochtend and avond stay apart", "2026-12-28", ["ochtend", "avond"],
            [("2026-12-28T07:00", "2026-12-28T13:00"), ("2026-12-28T16:00", "2026-12-28T23:00")]),
        new("the whole day", "2026-12-28", ["ochtend", "middag", "avond"], [("2026-12-28T07:00", "2026-12-28T23:00")]),
        new("the order of the dayparts does not matter", "2026-12-28", ["avond", "ochtend"],
            [("2026-12-28T07:00", "2026-12-28T13:00"), ("2026-12-28T16:00", "2026-12-28T23:00")]),
        new("a summer day", "2027-07-15", ["middag"], [("2027-07-15T11:00", "2027-07-15T18:00")]),
        new("the day summer time starts", "2027-03-28", ["ochtend", "avond"],
            [("2027-03-28T07:00", "2027-03-28T13:00"), ("2027-03-28T16:00", "2027-03-28T23:00")]),
        new("the day summer time ends", "2026-10-25", ["ochtend", "middag"], [("2026-10-25T07:00", "2026-10-25T18:00")]),
        new("nothing is rented", "2026-12-28", [], []),
    ];

    /// <summary>The blocked period of <c>ochtend</c> on 2026-12-28 is 07:00 to 13:00; of <c>ochtend</c> and <c>avond</c>, 07:00 to 13:00 and 16:00 to 23:00.</summary>
    internal static readonly OverlapCase[] Overlaps =
    [
        new("inside", "2026-12-28", ["ochtend"], "2026-12-28T08:00", "2026-12-28T09:00", true),
        new("around it", "2026-12-28", ["ochtend"], "2026-12-27T20:00", "2026-12-29T08:00", true),
        new("starting inside", "2026-12-28", ["ochtend"], "2026-12-28T12:59", "2026-12-28T15:00", true),
        new("ending inside", "2026-12-28", ["ochtend"], "2026-12-28T05:00", "2026-12-28T07:01", true),
        new("ending where it starts does not conflict", "2026-12-28", ["ochtend"], "2026-12-28T05:00", "2026-12-28T07:00", false),
        new("starting where it ends does not conflict", "2026-12-28", ["ochtend"], "2026-12-28T13:00", "2026-12-28T15:00", false),
        new("the day before", "2026-12-28", ["ochtend"], "2026-12-27T08:00", "2026-12-27T12:00", false),
        new("in the gap between two dayparts", "2026-12-28", ["ochtend", "avond"], "2026-12-28T13:00", "2026-12-28T16:00", false),
        new("across the gap", "2026-12-28", ["ochtend", "avond"], "2026-12-28T12:00", "2026-12-28T17:00", true),
        new("nothing rented", "2026-12-28", [], "2026-12-28T08:00", "2026-12-28T09:00", false),
    ];

    /// <summary>The instant a local time in Amsterdam is reached.</summary>
    internal static DateTimeOffset Instant(string local) =>
        new(TimeZoneInfo.ConvertTimeToUtc(DateTime.ParseExact(local, "yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture), TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam")), TimeSpan.Zero);
}

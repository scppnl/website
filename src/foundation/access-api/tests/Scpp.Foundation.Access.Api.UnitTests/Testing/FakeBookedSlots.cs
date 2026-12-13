using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Reservations;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>The held dayparts as the booking API records them, in memory: what a test says is held, and what the API asked for.</summary>
internal sealed class FakeBookedSlots : IBookedSlotReader
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    private readonly List<BookedSlot> slots = [];

    /// <summary>Set to make every read fail, as when Firestore cannot be reached.</summary>
    internal bool Down { get; set; }

    /// <summary>When set, the first read finds no slot, as when the reservation is approved only after the first check.</summary>
    internal bool HideFromTheFirstRead { get; set; }

    private Action? afterReads;
    private int afterReadCount;

    /// <summary>Runs <paramref name="action"/> once, after this many reads, as when a reservation is approved in between two of them.</summary>
    internal void AfterReads(int count, Action action)
    {
        afterReadCount = count;
        afterReads = action;
    }

    /// <summary>The ranges the API asked for, as (from, to).</summary>
    internal List<(DateTimeOffset From, DateTimeOffset To)> Reads { get; } = [];

    /// <summary>A time on the clock in Amsterdam, as the instant it is.</summary>
    internal static DateTimeOffset At(int year, int month, int day, int hour, int minute = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified), Amsterdam), TimeSpan.Zero);

    /// <summary>Holds the time from <paramref name="startHour"/> to <paramref name="endHour"/> on <paramref name="day"/> in Amsterdam.</summary>
    internal void Hold(DateOnly day, int startHour, int endHour, string bookingId = "booking-1") =>
        slots.Add(new BookedSlot(At(day.Year, day.Month, day.Day, startHour), At(day.Year, day.Month, day.Day, endHour), bookingId));

    /// <summary>Holds a daypart by its instants.</summary>
    internal void Hold(DateTimeOffset start, DateTimeOffset end, string bookingId = "booking-1") => slots.Add(new BookedSlot(start, end, bookingId));

    public Task<IReadOnlyList<BookedSlot>> ReadAsync(DateTimeOffset from, DateTimeOffset to, Scpp.Shared.Firestore.FirestoreTransaction? transaction, CancellationToken cancellationToken)
    {
        Reads.Add((from, to));
        if (Down) {
            throw new GoogleUnavailableException("network");
        }

        IReadOnlyList<BookedSlot> found = HideFromTheFirstRead && Reads.Count == 1 ? [] : [.. slots.Where(slot => slot.Start < to && from < slot.End)];
        if (afterReads is { } action && Reads.Count == afterReadCount) {
            afterReads = null;
            action();
        }

        return Task.FromResult(found);
    }
}

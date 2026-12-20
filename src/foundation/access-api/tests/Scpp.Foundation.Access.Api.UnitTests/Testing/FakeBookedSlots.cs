using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Reservations;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal sealed class FakeBookedSlots : IBookedSlotReader
{
    private static readonly TimeZoneInfo Amsterdam = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    private readonly List<BookedSlot> slots = [];

    internal bool Down { get; set; }

    internal bool HideFromTheFirstRead { get; set; }

    private Action? afterReads;
    private int afterReadCount;

    internal void AfterReads(int count, Action action)
    {
        afterReadCount = count;
        afterReads = action;
    }

    internal List<(DateTimeOffset From, DateTimeOffset To)> Reads { get; } = [];

    internal static DateTimeOffset At(int year, int month, int day, int hour, int minute = 0) =>
        new(TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified), Amsterdam), TimeSpan.Zero);

    internal void Hold(DateOnly day, int startHour, int endHour, string bookingId = "booking-1") =>
        slots.Add(new BookedSlot(At(day.Year, day.Month, day.Day, startHour), At(day.Year, day.Month, day.Day, endHour), bookingId));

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

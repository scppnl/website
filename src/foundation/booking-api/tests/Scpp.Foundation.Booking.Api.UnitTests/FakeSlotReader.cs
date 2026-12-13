using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal sealed class FakeSlotReader : ISlotReader
{
    internal List<TakenDaypart> Taken { get; } = [];
    internal int Calls { get; private set; }
    internal bool Fail { get; set; }

    public Task<IReadOnlyList<TakenDaypart>> TakenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        Calls++;
        return Fail
            ? throw new FirestoreException("provider-error")
            : Task.FromResult<IReadOnlyList<TakenDaypart>>([.. Taken.Where(slot => slot.Date >= from && slot.Date <= to)]);
    }

    public Task<IReadOnlyList<StoredSlot>> OnDayAsync(DateOnly day, CancellationToken cancellationToken) => throw new NotSupportedException();
}

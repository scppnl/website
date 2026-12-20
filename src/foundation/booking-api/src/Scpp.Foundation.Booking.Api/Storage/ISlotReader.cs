namespace Scpp.Foundation.Booking.Api.Storage;

internal interface ISlotReader
{
    Task<IReadOnlyList<TakenDaypart>> TakenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredSlot>> OnDayAsync(DateOnly day, CancellationToken cancellationToken);
}

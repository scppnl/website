namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Reads which dayparts are held. The call can throw <see cref="Scpp.Shared.Firestore.FirestoreException"/>.</summary>
internal interface ISlotReader
{
    /// <summary>The held dayparts from <paramref name="from"/> to <paramref name="to"/>, both included, by date and then in day order.</summary>
    Task<IReadOnlyList<TakenDaypart>> TakenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>The slot documents of one day with their versions, including those that ran out but are not deleted yet.</summary>
    Task<IReadOnlyList<StoredSlot>> OnDayAsync(DateOnly day, CancellationToken cancellationToken);
}

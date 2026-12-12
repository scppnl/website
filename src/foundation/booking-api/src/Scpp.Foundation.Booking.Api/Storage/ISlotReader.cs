namespace Scpp.Foundation.Booking.Api.Storage;

/// <summary>Reads which dayparts are held. The call can throw <see cref="Scpp.Shared.Firestore.FirestoreException"/>.</summary>
internal interface ISlotReader
{
    /// <summary>The held dayparts from <paramref name="from"/> to <paramref name="to"/>, both included, by date and then in day order.</summary>
    Task<IReadOnlyList<TakenDaypart>> TakenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

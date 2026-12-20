using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Reservations;

/// <summary>The booking API's slot documents hold no personal data.</summary>
internal interface IBookedSlotReader
{
    /// <summary>Read in a <paramref name="transaction"/>, the commit that ends it does not apply when a slot has appeared in this time since.</summary>
    Task<IReadOnlyList<BookedSlot>> ReadAsync(DateTimeOffset from, DateTimeOffset to, FirestoreTransaction? transaction, CancellationToken cancellationToken);
}

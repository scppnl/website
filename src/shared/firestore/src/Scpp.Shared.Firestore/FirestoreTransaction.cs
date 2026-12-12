namespace Scpp.Shared.Firestore;

/// <summary>
/// An open read-write transaction of Firestore, from <see cref="FirestoreClient.BeginTransactionAsync"/>. A query run in it and
/// the commit that ends it see one consistent state: the commit does not apply when a document the transaction read has changed
/// since, or when a document that matches its query has appeared.
/// </summary>
/// <param name="Id">The transaction id Firestore answered with, passed back unchanged.</param>
public sealed record FirestoreTransaction(string Id);

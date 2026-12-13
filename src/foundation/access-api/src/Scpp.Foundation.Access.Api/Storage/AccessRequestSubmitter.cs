using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// Stores a new access request only while its period is still free. Whoever asks has already been told the period was free, but
/// Bold was asked after that, and a reservation can be approved in the meantime. So the slots of that time are read again in a
/// Firestore transaction, and the request is created as the commit that ends it: Firestore does not apply the commit when a slot has
/// been held in that time since the read, and the request is then not stored.
/// </summary>
internal sealed class AccessRequestSubmitter(FirestoreClient firestore, BlockedPeriodReader blockedPeriods, ILogger<AccessRequestSubmitter> logger)
{
    /// <summary>
    /// An id is random, so a clash is not expected, and a transaction that Firestore aborts is rare: a few fresh tries make both harmless.
    /// </summary>
    private const int Attempts = 3;

    /// <summary>
    /// Stores the request and returns it as stored, which can carry another id than the one given when that one was taken; null when
    /// the period is reserved and nothing was written. Throws <see cref="GoogleUnavailableException"/> when that could not be decided.
    /// </summary>
    internal async Task<StoredAccessRequest?> CreateIfFreeAsync(AccessRequestRecord request, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++) {
            var (stored, reserved) = await TryAsync(request, cancellationToken);
            if (stored is not null || reserved) {
                return stored;
            }

            request = request with { Id = AccessRequestId.New() };
        }

        throw new GoogleUnavailableException("contention");
    }

    /// <summary>One transaction: the request when it is stored, or whether the period is reserved; neither when it has to be tried again.</summary>
    private async Task<(StoredAccessRequest? Stored, bool Reserved)> TryAsync(AccessRequestRecord request, CancellationToken cancellationToken)
    {
        var transaction = await BeginAsync(cancellationToken);
        var open = true;
        try {
            if ((await blockedPeriods.ReadAsync(request.Start, request.End, transaction, cancellationToken)).Count > 0) {
                return (null, true);
            }

            var create = FirestoreWrite.Create(FirestoreAccessRequestStore.Collection, request.Id, FirestoreAccessRequestDocument.ToContent(request));
            var result = await firestore.CommitAsync([create], transaction, cancellationToken);
            // Whether or not it applied, a commit ends the transaction.
            open = false;
            return result.Outcome == FirestoreCommitOutcome.Committed ? (new StoredAccessRequest(request, result.UpdateTimes[0]!), false) : (null, false);
        } catch (FirestoreException exception) {
            open = false;
            await RollbackAsync(transaction);
            throw new GoogleUnavailableException(exception.Category, exception);
        } finally {
            if (open) {
                await RollbackAsync(transaction);
            }
        }
    }

    private async Task<FirestoreTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        try {
            return await firestore.BeginTransactionAsync(cancellationToken);
        } catch (FirestoreException exception) {
            throw new GoogleUnavailableException(exception.Category, exception);
        }
    }

    /// <summary>Releases what the transaction locked. Failing to is not worth failing the request for: the locks time out.</summary>
    private async Task RollbackAsync(FirestoreTransaction transaction)
    {
        try {
            await firestore.RollbackAsync(transaction, CancellationToken.None);
        } catch (FirestoreException exception) {
            logger.LogWarning(exception, "A Firestore transaction could not be rolled back: {FailureCategory}", exception.Category);
        }
    }
}

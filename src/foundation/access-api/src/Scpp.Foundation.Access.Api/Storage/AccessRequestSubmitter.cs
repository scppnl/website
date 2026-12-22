using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Api.Policies;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Shared.Firestore;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>Whoever asks has already been told the period was free, but Bold was asked after that, and a reservation can be approved in the meantime. So the slots of that time are read again in a Firestore transaction, and the request is created as the commit that ends it: Firestore does not apply the commit when a slot has been held in that time since the read, and the request is then not stored.</summary>
internal sealed class AccessRequestSubmitter(
    FirestoreClient firestore, BlockedPeriodReader blockedPeriods, AutomaticApprovalDecider automatic, ILogger<AccessRequestSubmitter> logger)
{
    /// <summary>
    /// An id is random, so a clash is not expected, and a transaction that Firestore aborts is rare: a few fresh tries make both harmless.
    /// </summary>
    private const int Attempts = 3;

    /// <summary><see langword="null"/> when the period is reserved. With an <paramref name="approval"/> the request is created as approved, if that still holds.</summary>
    internal async Task<StoredAccessRequest?> CreateIfFreeAsync(
        AccessRequestRecord request, AutomaticApproval? approval, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++) {
            var (stored, reserved) = await TryAsync(request, approval, cancellationToken);
            if (stored is not null || reserved) {
                return stored;
            }

            request = request with { Id = AccessRequestId.New() };
        }

        throw new GoogleUnavailableException("contention");
    }

    private async Task<(StoredAccessRequest? Stored, bool Reserved)> TryAsync(
        AccessRequestRecord request, AutomaticApproval? approval, CancellationToken cancellationToken)
    {
        var transaction = await BeginAsync(cancellationToken);
        var open = true;
        try {
            if ((await blockedPeriods.ReadAsync(request.Start, request.End, transaction, cancellationToken)).Count > 0) {
                return (null, true);
            }

            // Decided again in every transaction, on what that transaction reads.
            var record = approval is null ? request : await automatic.DecideAsync(request, approval, transaction, cancellationToken);
            var create = FirestoreWrite.Create(FirestoreAccessRequestStore.Collection, record.Id, FirestoreAccessRequestDocument.ToContent(record));
            var result = await firestore.CommitAsync([create], transaction, cancellationToken);
            // Whether or not it applied, a commit ends the transaction.
            open = false;
            return result.Outcome == FirestoreCommitOutcome.Committed ? (new StoredAccessRequest(record, result.UpdateTimes[0]!), false) : (null, false);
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

    /// <summary>Failing to is not worth failing the request for: the locks time out.</summary>
    private async Task RollbackAsync(FirestoreTransaction transaction)
    {
        try {
            await firestore.RollbackAsync(transaction, CancellationToken.None);
        } catch (FirestoreException exception) {
            logger.LogWarning(exception, "A Firestore transaction could not be rolled back: {FailureCategory}", exception.Category);
        }
    }
}

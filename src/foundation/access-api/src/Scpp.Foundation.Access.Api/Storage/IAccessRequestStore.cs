using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>A request whose retention has ended counts as gone, whether or not Firestore has deleted its document yet.</summary>
internal interface IAccessRequestStore
{
    Task<bool> TryClaimBoardNotificationAsync(string memberId, DateTimeOffset submittedAt, CancellationToken cancellationToken);

    /// <summary>The hourly claim of the mail about an automatic approval, apart from the one of new requests, so neither silences the other.</summary>
    Task<bool> TryClaimApprovalNotificationAsync(string memberId, DateTimeOffset submittedAt, CancellationToken cancellationToken);

    Task<StoredAccessRequest?> GetAsync(string id, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredAccessRequest>> ListAsync(AccessRequestStatus? status, CancellationToken cancellationToken);

    Task<AccessRequestUpdate> UpdateAsync(AccessRequestRecord request, string updateTime, CancellationToken cancellationToken);
}

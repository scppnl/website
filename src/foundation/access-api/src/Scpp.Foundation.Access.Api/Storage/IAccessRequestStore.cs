using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>
/// Where access requests are kept. Every method throws <see cref="Google.GoogleUnavailableException"/> when the store could not
/// be reached or answered with something unusable. A request whose retention has ended counts as gone, whether or not
/// Firestore has deleted its document yet.
/// </summary>
internal interface IAccessRequestStore
{
    /// <summary>
    /// Stores a new request and returns it as stored, which can carry another id than the one given when that one was taken.
    /// </summary>
    Task<StoredAccessRequest> CreateAsync(AccessRequestRecord request, CancellationToken cancellationToken);

    /// <summary>Reserves the board e-mail for this requester and UTC hour, if it has not already been reserved.</summary>
    Task<bool> TryClaimBoardNotificationAsync(string memberId, DateTimeOffset submittedAt, CancellationToken cancellationToken);

    /// <summary>The request with this id, or null when there is none.</summary>
    Task<StoredAccessRequest?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>The requests with their versions, only those with this status when given, in no particular order.</summary>
    Task<IReadOnlyList<StoredAccessRequest>> ListAsync(AccessRequestStatus? status, CancellationToken cancellationToken);

    /// <summary>
    /// Writes the status, decision and history of the request, but only if the document is still at <paramref name="updateTime"/>,
    /// the version it was read at, and returns the new version.
    /// </summary>
    Task<AccessRequestUpdate> UpdateAsync(AccessRequestRecord request, string updateTime, CancellationToken cancellationToken);
}

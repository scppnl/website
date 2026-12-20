namespace Scpp.Foundation.Booking.Api.WebKeys;

internal interface IBookingWebKeyProvider
{
    /// <summary>
    /// The first step of an issue: whoever receives the access, made or found by reference, or null when that cannot be told safely.
    /// The caller saves the id before the second step, so that whatever the second step makes can be found again.
    /// <paramref name="knownReceiverId"/> is the one that was saved by an earlier attempt, which is used as it is.
    /// </summary>
    Task<long?> EnsureReceiverAsync(WebKeyRequest request, long? knownReceiverId, CancellationToken cancellationToken);

    /// <summary>
    /// Reconcile by reference and return the same native URL on repeats, including recovery from a lost response.
    /// Return a URL only when it grants exactly the requested doors and periods. Return a result without a URL when that
    /// access cannot be represented, an earlier attempt cannot be reconciled safely, or the provider fails.
    /// </summary>
    Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, long receiverId, CancellationToken cancellationToken);

    /// <summary>
    /// With the share id of the issue, that share is revoked and already gone counts as revoked. Without it the share is looked up,
    /// through the saved receiver when there is one; one that is not found counts as revoked only when that lookup was exact, which
    /// is when the receiver is known or when nothing exists under the reference at all. The receiver is deleted only while it is still
    /// the one that was made for this reservation, so a person's account that someone linked to it is never removed.
    /// </summary>
    Task<bool> RevokeAsync(string reference, string bookingId, long? shareId, long? receiverId, CancellationToken cancellationToken);

    bool IsWebKeyUrl(Uri url);
}

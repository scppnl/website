namespace Scpp.Foundation.Booking.Api.WebKeys;

internal interface IBookingWebKeyProvider
{
    /// <summary>
    /// Reconcile by reference and return the same native URL on repeats, including recovery from a lost response.
    /// Return a URL only when it grants exactly the requested doors and periods. Return a result without a URL when that
    /// access cannot be represented, an earlier attempt cannot be reconciled safely, or the provider fails.
    /// </summary>
    Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// With the share id of the issue, that share is revoked and already gone counts as revoked. Without it the share is looked up by
    /// reference; one that is not found is not revoked, because that cannot be told from a lookup that missed it.
    /// </summary>
    Task<bool> RevokeAsync(string reference, long? shareId, CancellationToken cancellationToken);

    bool IsWebKeyUrl(Uri url);
}

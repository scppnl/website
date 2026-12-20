namespace Scpp.Foundation.Booking.Api.WebKeys;

internal interface IBookingWebKeyProvider
{
    /// <summary>
    /// Reconcile by reference and return the same native URL on repeats, including recovery from a lost response.
    /// Return a URL only when it grants exactly the requested doors and periods. Return RequiresReview when that
    /// access cannot be represented or an earlier attempt cannot be reconciled safely.
    /// </summary>
    Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, CancellationToken cancellationToken);

    Task<bool> RevokeAsync(string reference, CancellationToken cancellationToken);

    bool IsWebKeyUrl(Uri url);
}

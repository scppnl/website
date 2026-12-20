namespace Scpp.Foundation.Booking.Api.WebKeys;

internal interface IBookingWebKeyProvider
{
    /// <summary>
    /// Reconcile by reference and return the same native URL on repeats, including recovery from a lost response.
    /// Return a URL only when it grants exactly the requested doors and periods. Return a result without a URL when that
    /// access cannot be represented, an earlier attempt cannot be reconciled safely, or the provider fails.
    /// </summary>
    Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, CancellationToken cancellationToken);

    Task<bool> RevokeAsync(string reference, CancellationToken cancellationToken);

    bool IsWebKeyUrl(Uri url);
}

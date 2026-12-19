namespace Scpp.Foundation.Booking.Api.WebKeys;

internal interface IBookingWebKeyProvider
{
    /// <summary>
    /// Reconcile by reference and return the same native URL on repeats, including recovery from a lost response.
    /// Return a URL only when it grants exactly the requested doors and periods. Return RequiresReview when that
    /// access cannot be represented or an earlier attempt cannot be reconciled safely.
    /// </summary>
    Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, CancellationToken cancellationToken);

    /// <summary>Confirm that the reference grants no access, including when it was never created.</summary>
    Task<bool> RevokeAsync(string reference, CancellationToken cancellationToken);

    /// <summary>Check the HTTPS origin against the official WebKey origins before a URL can be shared.</summary>
    bool IsWebKeyUrl(Uri url);
}

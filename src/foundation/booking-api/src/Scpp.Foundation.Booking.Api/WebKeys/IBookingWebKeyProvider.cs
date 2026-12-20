namespace Scpp.Foundation.Booking.Api.WebKeys;

internal interface IBookingWebKeyProvider
{
    /// <summary>
    /// Reconcile by reference and return the same native URL on repeats, including recovery from a lost response.
    /// Return a URL only when it grants exactly the requested doors and periods. Return a result without a URL when that
    /// access cannot be represented, an earlier attempt cannot be reconciled safely, or the provider fails. Never throw
    /// for a failure of the provider.
    /// </summary>
    Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, CancellationToken cancellationToken);

    /// <summary>Confirm that the reference grants no access, including when it was never created. False when that cannot be confirmed.</summary>
    Task<bool> RevokeAsync(string reference, CancellationToken cancellationToken);

    /// <summary>Check the HTTPS origin against the official WebKey origins before a URL can be shared.</summary>
    bool IsWebKeyUrl(Uri url);
}

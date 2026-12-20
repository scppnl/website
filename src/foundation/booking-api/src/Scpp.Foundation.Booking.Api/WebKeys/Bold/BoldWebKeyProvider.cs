namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// Reservation WebKeys on Bold. A reservation is one Bold share, with a WebKey link, on the front door of its building (one
/// building) or on the device group with both front doors (both buildings). Renters have no Bold account, so every share goes to
/// the Bold user of <see cref="BoldWebKeySettings.Receiver"/> and the renter gets only the link. The key reference is the share's
/// external id.
/// </summary>
/// <remarks>
/// Every failure is a result, never an exception: a Bold that cannot be reached, refuses or answers with something unusable is
/// a failure, and a manager takes over the rental. What is logged is described at <see cref="BoldClient"/>; the WebKey is not.
/// </remarks>
internal sealed class BoldWebKeyProvider(BoldClient bold, BoldWebKeySettings settings, ILogger<BoldWebKeyProvider> logger) : IBookingWebKeyProvider
{
    private const string LargeFrontDoor = "large-front-door";
    private const string SmallFrontDoor = "small-front-door";

    public async Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, CancellationToken cancellationToken)
    {
        string category;
        try {
            return new(await TryIssueAsync(request, cancellationToken));
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            // The exception may carry a request or an answer. Report a category only; the client has logged the call.
            category = Category(exception);
        }

        logger.LogWarning("Bold could not issue a WebKey ({FailureCategory})", category);
        return new(Url: null);
    }

    public async Task<bool> RevokeAsync(string reference, CancellationToken cancellationToken)
    {
        string category;
        try {
            var shares = await bold.ListSharesAsync(cancellationToken);
            var own = shares.Where(share => share.ExternalId == reference).ToArray();
            // A list without a single external id is not one this API can recognize its shares in: do not call that "nothing to revoke".
            if (own.Length == 0 && shares.Count > 0 && shares.All(share => share.ExternalId is null)) {
                logger.LogWarning("Bold lists shares without external ids, so a WebKey cannot be revoked");
                return false;
            }

            foreach (var share in own) {
                await bold.DeleteShareAsync(share.Id, cancellationToken);
            }

            return true;
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            category = Category(exception);
        }

        logger.LogWarning("Bold could not revoke a WebKey ({FailureCategory})", category);
        return false;
    }

    public bool IsWebKeyUrl(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps &&
        (url.IdnHost == "boldsmartlock.com" || url.IdnHost.EndsWith(".boldsmartlock.com", StringComparison.Ordinal));

    private async Task<string?> TryIssueAsync(WebKeyRequest request, CancellationToken cancellationToken)
    {
        if (BuildShare(request) is not { } share) {
            logger.LogWarning("A WebKey cannot be issued for these doors and periods ({FailureCategory})", "unsupported");
            return null;
        }

        var created = await bold.CreateShareAsync(share, cancellationToken);
        if (created is not null) {
            return created.WebKey;
        }

        // The share exists already, as when an earlier answer was lost: take it over, with the link it has.
        var existing = (await bold.ListSharesAsync(cancellationToken)).FirstOrDefault(listed => listed.ExternalId == request.Reference);
        if (existing is null) {
            logger.LogWarning("Bold has a share with this external id, but it is not listed ({FailureCategory})", "not-found");
        }

        return existing?.WebKey;
    }

    /// <summary>The share for the request: one door or both, one unbroken period. Null when Bold cannot be asked for it.</summary>
    private BoldCreateShareRequest? BuildShare(WebKeyRequest request)
    {
        if (request.Periods is not [{ } period] || period.End <= period.Start || !BoldSharePeriod.IsRepresentable(period.Start, period.End)) {
            return null;
        }

        var source = SourceOf(request.Doors);
        if (source is null) {
            return null;
        }

        var local = BoldSharePeriod.Of(period.Start, period.End);
        return new()
        {
            OrganizationId = settings.OrganizationId,
            Source = source,
            Receiver = new() { UserId = settings.Receiver },
            StartDate = local.StartDate,
            StartTime = local.StartTime,
            EndDate = local.EndDate,
            EndTime = local.EndTime,
            ExternalId = request.Reference,
        };
    }

    private BoldShareSourceRequest? SourceOf(IReadOnlyList<string> doors) => doors switch
    {
        [LargeFrontDoor] => new() { DeviceId = settings.LargeFrontDoor },
        [SmallFrontDoor] => new() { DeviceId = settings.SmallFrontDoor },
        [LargeFrontDoor, SmallFrontDoor] or [SmallFrontDoor, LargeFrontDoor] => new() { DeviceGroupId = settings.BothFrontDoors },
        _ => null,
    };

    private static string Category(Exception exception) => exception switch
    {
        BoldUnavailableException bold => bold.Category,
        OperationCanceledException => "timeout",
        _ => "error",
    };
}

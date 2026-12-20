namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// Renters have no Bold account, so every share goes to the Bold user of <see cref="BoldWebKeySettings.Receiver"/> and the renter
/// gets only the link. The key reference is the share's external id.
/// </summary>
/// <remarks>Every failure is a result, never an exception: a manager takes over the rental.</remarks>
internal sealed class BoldWebKeyProvider(BoldClient bold, BoldWebKeySettings settings, ILogger<BoldWebKeyProvider> logger) : IBookingWebKeyProvider
{
    private const string LargeFrontDoor = "large-front-door";
    private const string SmallFrontDoor = "small-front-door";

    public async Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, CancellationToken cancellationToken)
    {
        string category;
        try {
            return await TryIssueAsync(request, cancellationToken);
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            // The exception may carry a request or an answer. Report a category only; the client has logged the call.
            category = Category(exception);
        }

        logger.LogWarning("Bold could not issue a WebKey ({FailureCategory})", category);
        return new(Url: null);
    }

    public async Task<bool> RevokeAsync(string reference, long? shareId, CancellationToken cancellationToken)
    {
        string category;
        try {
            return await TryRevokeAsync(reference, shareId, cancellationToken);
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            category = Category(exception);
        }

        logger.LogWarning("Bold could not revoke a WebKey ({FailureCategory})", category);
        return false;
    }

    public bool IsWebKeyUrl(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps &&
        (url.IdnHost == "boldsmartlock.com" || url.IdnHost.EndsWith(".boldsmartlock.com", StringComparison.Ordinal));

    private async Task<bool> TryRevokeAsync(string reference, long? shareId, CancellationToken cancellationToken)
    {
        if (shareId is { } id) {
            await bold.DeleteShareAsync(id, cancellationToken);
            return true;
        }

        // A list that does not hold the share cannot be told from a share that is gone: a manager checks.
        var own = (await bold.ListSharesAsync(cancellationToken)).Where(share => share.ExternalId == reference).ToArray();
        if (own.Length == 0) {
            logger.LogWarning("Bold has no share to revoke under this reference, so a WebKey cannot be confirmed revoked ({FailureCategory})", "not-found");
            return false;
        }

        foreach (var share in own) {
            await bold.DeleteShareAsync(share.Id, cancellationToken);
        }

        return true;
    }

    private async Task<WebKeyIssueResult> TryIssueAsync(WebKeyRequest request, CancellationToken cancellationToken)
    {
        if (BuildShare(request) is not { } share) {
            logger.LogWarning("A WebKey cannot be issued for these doors and periods ({FailureCategory})", "unsupported");
            return new(Url: null);
        }

        var created = await bold.CreateShareAsync(share, cancellationToken);
        if (created is not null) {
            return new(created.WebKey, created.ShareId);
        }

        // The share exists already, as when an earlier answer was lost: take it over, but only when it grants what was asked.
        var existing = (await bold.ListSharesAsync(cancellationToken)).FirstOrDefault(listed => listed.ExternalId == request.Reference);
        if (existing is null) {
            logger.LogWarning("Bold has a share with this external id, but it is not listed ({FailureCategory})", "not-found");
            return new(Url: null);
        }

        if (existing.Id <= 0 || !existing.Grants(share)) {
            logger.LogWarning("The existing share with this external id does not grant what was asked ({FailureCategory})", "mismatch");
            return new(Url: null);
        }

        return new(existing.WebKey, existing.Id);
    }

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

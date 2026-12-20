namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// Renters have no Bold account, so each reservation gets a temporary Bold user named after the renter, which Bold removes by itself,
/// and the share goes to that user. The key reference is the external id of both. The renter gets only the link.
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

    /// <summary>
    /// Each step looks before it creates, so a retry after a lost answer does not make a second user or share. The access is gone once
    /// the share is, so a user that cannot be deleted then is only logged: Bold removes it later.
    /// </summary>
    private async Task<bool> TryRevokeAsync(string reference, long? shareId, CancellationToken cancellationToken)
    {
        if (shareId is { } id) {
            await bold.DeleteShareAsync(id, cancellationToken);
        } else {
            foreach (var share in await bold.ListSharesAsync(reference, cancellationToken)) {
                await bold.DeleteShareAsync(share.Id, cancellationToken);
            }
        }

        await DeleteUserBestEffortAsync(reference, cancellationToken);
        return true;
    }

    private async Task DeleteUserBestEffortAsync(string reference, CancellationToken cancellationToken)
    {
        string category;
        try {
            foreach (var user in await bold.FindUsersAsync(reference, cancellationToken)) {
                await bold.DeleteUserAsync(user.Id, cancellationToken);
            }

            return;
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            category = Category(exception);
        }

        logger.LogWarning("The share is revoked, but Bold could not delete its temporary user ({FailureCategory})", category);
    }

    private async Task<WebKeyIssueResult> TryIssueAsync(WebKeyRequest request, CancellationToken cancellationToken)
    {
        if (!IsSupported(request)) {
            logger.LogWarning("A WebKey cannot be issued for these doors and periods ({FailureCategory})", "unsupported");
            return new(Url: null);
        }

        var userId = await FindOrCreateUserAsync(request, cancellationToken);
        if (userId is null) {
            return new(Url: null);
        }

        var share = BuildShare(request, userId.Value);
        var existing = await bold.ListSharesAsync(request.Reference, cancellationToken);
        if (existing.Count == 0) {
            var created = await bold.CreateShareAsync(share, cancellationToken);
            return created is null ? new(Url: null) : new(created.WebKey, created.ShareId);
        }

        // The share exists already, as when an earlier answer was lost: take it over, but only when it grants what was asked.
        if (existing is not [{ } only] || only.Id <= 0 || !only.Grants(share)) {
            logger.LogWarning("The existing shares under this reference are not exactly the one asked for ({FailureCategory})", "mismatch");
            return new(Url: null);
        }

        return new(only.WebKey, only.Id);
    }

    private async Task<long?> FindOrCreateUserAsync(WebKeyRequest request, CancellationToken cancellationToken)
    {
        var users = await bold.FindUsersAsync(request.Reference, cancellationToken);
        if (users.Count > 1) {
            logger.LogWarning("Bold has more than one user under this reference ({FailureCategory})", "ambiguous");
            return null;
        }

        if (users.Count == 1) {
            return users[0].Id;
        }

        var name = BoldUserName.From(request.RenterName);
        return await bold.CreateUserAsync(new()
        {
            OrganizationId = settings.OrganizationId,
            FirstName = name.FirstName,
            LastName = name.LastName,
            ExternalId = request.Reference,
            Remarks = $"Reservering {request.BookingId}",
        }, cancellationToken);
    }

    private bool IsSupported(WebKeyRequest request) =>
        request.Periods is [{ } period] && period.End > period.Start && BoldSharePeriod.IsRepresentable(period.Start, period.End) &&
        SourceOf(request.Doors) is not null;

    /// <summary>Only for a request that <see cref="IsSupported"/>.</summary>
    private BoldCreateShareRequest BuildShare(WebKeyRequest request, long userId)
    {
        var period = request.Periods[0];
        var local = BoldSharePeriod.Of(period.Start, period.End);
        return new()
        {
            OrganizationId = settings.OrganizationId,
            Source = SourceOf(request.Doors)!,
            Receiver = new() { UserId = userId },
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

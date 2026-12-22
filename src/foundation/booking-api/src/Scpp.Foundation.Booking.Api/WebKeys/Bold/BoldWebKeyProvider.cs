namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>
/// Renters have no Bold account, so each reservation gets a temporary Bold user named after the renter, which Bold removes by itself,
/// and the share goes to that user. The key reference is the external id of both. The renter gets only the link.
/// </summary>
/// <remarks>Every failure is a result, never an exception: a manager takes over the rental.</remarks>
internal sealed class BoldWebKeyProvider(BoldClient bold, BoldWebKeySettings settings, TimeProvider clock, ILogger<BoldWebKeyProvider> logger)
    : IBookingWebKeyProvider
{
    private const string LargeFrontDoor = "large-front-door";
    private const string SmallFrontDoor = "small-front-door";

    public async Task<long?> EnsureReceiverAsync(WebKeyRequest request, long? knownReceiverId, CancellationToken cancellationToken)
    {
        string category;
        try {
            return await TryEnsureReceiverAsync(request, knownReceiverId, cancellationToken);
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            // The exception may carry a request or an answer. Report a category only; the client has logged the call.
            category = Category(exception);
        }

        logger.LogWarning("Bold could not make the receiver of a WebKey ({FailureCategory})", category);
        return null;
    }

    public async Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, long receiverId, CancellationToken cancellationToken)
    {
        string category;
        try {
            return await TryIssueAsync(request, receiverId, cancellationToken);
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            category = Category(exception);
        }

        logger.LogWarning("Bold could not issue a WebKey ({FailureCategory})", category);
        return new(Url: null);
    }

    public async Task<bool> RevokeAsync(string reference, string bookingId, long? shareId, long? receiverId, CancellationToken cancellationToken)
    {
        string category;
        try {
            return await TryRevokeAsync(reference, bookingId, shareId, receiverId, cancellationToken);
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
    /// The access is gone once the share is, so a user that cannot be deleted then is only logged: Bold removes it later. A user is
    /// deleted by the id that was saved, or when the reference finds exactly one; with several none is, because it is unclear which
    /// is ours. A share that is not found counts as revoked only when the lookup was exact: through the saved user, or by a
    /// reference under which no user exists, so nothing was ever made.
    /// </summary>
    private async Task<bool> TryRevokeAsync(string reference, string bookingId, long? shareId, long? receiverId, CancellationToken cancellationToken)
    {
        if (shareId is { } id) {
            await bold.DeleteShareAsync(id, cancellationToken);
            await DeleteUserBestEffortAsync(reference, bookingId, receiverId, LookupOf(receiverId), cancellationToken);
            return true;
        }

        return await RevokeWithoutShareIdAsync(reference, bookingId, receiverId, cancellationToken);
    }

    private async Task<bool> RevokeWithoutShareIdAsync(string reference, string bookingId, long? receiverId, CancellationToken cancellationToken)
    {
        var userId = receiverId;
        var shares = await bold.ListSharesAsync(reference, receiverId, cancellationToken);
        if (shares.Count == 0 && receiverId is null) {
            var users = await bold.FindUsersAsync(reference, cancellationToken);
            if (users.Count == 0) {
                return true;
            }

            if (users.Count > 1) {
                logger.LogWarning("Bold has more than one user under this reference, so no share can be told to be absent ({FailureCategory})", "ambiguous");
                return false;
            }

            userId = users[0].Id;
            shares = await bold.ListSharesAsync(reference, userId, cancellationToken);
        }

        foreach (var share in shares) {
            await bold.DeleteShareAsync(share.Id, cancellationToken);
        }

        await DeleteUserBestEffortAsync(reference, bookingId, userId, LookupOf(receiverId), cancellationToken);
        return true;
    }

    /// <summary>Where the user id came from, for the log: saved on the reservation, or found through the reference.</summary>
    private static string LookupOf(long? receiverId) => receiverId is null ? "reference" : "saved-id";

    /// <summary>
    /// Someone can have linked the user to a person's account since it was made, and deleting it would delete that person: it is
    /// fetched first, and only deleted while it is still the temporary user of this reservation.
    /// </summary>
    private async Task DeleteUserBestEffortAsync(string reference, string bookingId, long? userId, string lookup, CancellationToken cancellationToken)
    {
        string category;
        try {
            logger.LogInformation("Deleting the temporary user of reservation {BookingId} ({UserLookup})", bookingId, lookup);
            if (await FindUserAsync(reference, bookingId, userId, cancellationToken) is not { } user) {
                return;
            }

            var failedChecks = user.MismatchesFor(reference, bookingId);
            if (failedChecks.Count == 0) {
                LogDeletion(user.Id, bookingId, await bold.DeleteUserAsync(user.Id, cancellationToken));
            } else {
                LogMismatch(user, failedChecks, reference, bookingId, lookup);
            }

            return;
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            category = Category(exception);
        }

        logger.LogWarning("The share is revoked, but Bold could not delete its temporary user ({FailureCategory})", category);
    }

    private void LogDeletion(long userId, string bookingId, bool accepted)
    {
        if (accepted) {
            logger.LogInformation("Bold accepted the deletion of temporary user {BoldUserId} of reservation {BookingId}", userId, bookingId);
        } else {
            logger.LogInformation("Bold no longer knew temporary user {BoldUserId} of reservation {BookingId} when deleting it ({FailureCategory})", userId, bookingId, "already-gone");
        }
    }

    private async Task<BoldUser?> FindUserAsync(string reference, string bookingId, long? userId, CancellationToken cancellationToken)
    {
        if (userId is not { } id) {
            return await OnlyUserUnderAsync(bookingId, reference, cancellationToken);
        }

        var user = await bold.GetUserAsync(id, cancellationToken);
        if (user is null) {
            logger.LogWarning("Bold does not know temporary user {BoldUserId} of reservation {BookingId} ({FailureCategory})", id, bookingId, "not-found");
        }

        return user;
    }

    /// <summary>Logs which checks failed and the names of the fields Bold sent, never a value: they can hold the renter's personal data.</summary>
    private void LogMismatch(BoldUser user, IReadOnlyList<string> failedChecks, string reference, string bookingId, string lookup)
    {
        logger.LogWarning(
            "No user is deleted: it is not the temporary user of the reservation any more ({FailureCategory}); reservation {BookingId}, user {BoldUserId} ({UserLookup}), failed checks {FailedChecks}, fields present {PresentFields}, other fields {OtherFields}, account {AccountKind} with keys {AccountKeys}, invitation {InvitationKind}, external id matches {ExternalIdMatches}, remarks match {RemarksMatches}",
            "mismatch", bookingId, user.Id, lookup, failedChecks, user.PresentFields(), user.Other?.Keys.ToArray() ?? [],
            user.AccountKind, user.AccountKeys, user.InvitationKind, user.ExternalId == reference, user.Remarks == $"Reservering {bookingId}");
    }

    private async Task<BoldUser?> OnlyUserUnderAsync(string bookingId, string reference, CancellationToken cancellationToken)
    {
        var users = await bold.FindUsersAsync(reference, cancellationToken);
        if (users is [{ } only]) {
            return only;
        }

        logger.LogWarning("No user is deleted: Bold has none or several under this reference of reservation {BookingId} ({FailureCategory}); {UserCount} found", bookingId, "ambiguous", users.Count);
        return null;
    }

    private async Task<long?> TryEnsureReceiverAsync(WebKeyRequest request, long? knownReceiverId, CancellationToken cancellationToken)
    {
        if (!IsSupported(request)) {
            logger.LogWarning("A WebKey cannot be issued for these doors and periods ({FailureCategory})", "unsupported");
            return null;
        }

        return knownReceiverId ?? await FindOrCreateUserAsync(request, cancellationToken);
    }

    /// <summary>Looks before it creates, so a retry after a lost answer does not make a second user.</summary>
    private async Task<long?> FindOrCreateUserAsync(WebKeyRequest request, CancellationToken cancellationToken)
    {
        var users = await bold.FindUsersAsync(request.Reference, cancellationToken);
        if (users.Count > 1) {
            logger.LogWarning("Bold has more than one user under this reference ({FailureCategory})", "ambiguous");
            return null;
        }

        if (users.Count == 1) {
            if (users[0].IsTemporaryUserOf(request.Reference, request.BookingId)) {
                return users[0].Id;
            }

            logger.LogWarning("The user under this reference is not the temporary user of the reservation any more ({FailureCategory})", "mismatch");
            return null;
        }

        var name = BoldUserName.From(request.RenterName);
        return await bold.CreateUserAsync(new()
        {
            OrganizationId = settings.OrganizationId,
            FirstName = name.FirstName,
            LastName = name.LastName,
            ExternalId = request.Reference,
            Remarks = $"Reservering {request.BookingId}",
            AutoRemoveAfter = BoldAutoRemoveAfterExtensions.CoveringRentalEnd(request.Periods[0].End, clock.GetUtcNow()),
        }, cancellationToken);
    }

    /// <summary>The share is looked for first, through the receiver, so that one whose answer was lost is taken over, not made twice.</summary>
    private async Task<WebKeyIssueResult> TryIssueAsync(WebKeyRequest request, long receiverId, CancellationToken cancellationToken)
    {
        var share = BuildShare(request, receiverId);
        var existing = await bold.ListSharesAsync(request.Reference, receiverId, cancellationToken);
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

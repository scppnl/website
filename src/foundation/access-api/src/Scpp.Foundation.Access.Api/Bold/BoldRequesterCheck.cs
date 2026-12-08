namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>
/// The read-only question the request form asks before a request is stored: does Bold know the requester? It only looks users up
/// and never creates anything, and it answers "no user" only when Bold clearly says so. Bold being unreachable or giving an odd
/// answer lets the request through, because the check at approval still catches a requester Bold does not know.
/// </summary>
internal sealed class BoldRequesterCheck(BoldClient bold, ILogger<BoldRequesterCheck> logger)
{
    /// <summary>True when Bold has no user in the organization with this e-mail address.</summary>
    internal async Task<bool> HasNoUserAsync(string email, CancellationToken cancellationToken)
    {
        try {
            var found = await bold.FindUserIdsByEmailAsync(email, cancellationToken);
            if (found.Count > 1) {
                // An e-mail address is a Bold user's login, so this should not happen. The manager's check decides.
                logger.LogWarning("Bold found {UserCount} users for a requester; the request is let through", found.Count);
            }

            if (found.Count == 0) {
                logger.LogInformation("Bold has no user for the requester; the request is refused");
            }

            return found.Count == 0;
        } catch (BoldUnavailableException exception) {
            logger.LogWarning(exception, "Bold could not be asked whether the requester has an account; the request is let through ({FailureCategory}, status {BoldStatus}, code {BoldErrorCode})",
                exception.Category, exception.ProviderStatus, exception.ProviderCode);
            return false;
        }
    }
}

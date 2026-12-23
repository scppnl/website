namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>It only looks users up and never creates anything, and it answers "no user" only when Bold clearly says so. Bold being unreachable or giving an odd answer lets the request through, because the check at approval still catches a requester Bold does not know.</summary>
internal sealed class BoldRequesterCheck(BoldClient bold, ILogger<BoldRequesterCheck> logger)
{
    internal async Task<BoldRequester> CheckAsync(string email, CancellationToken cancellationToken)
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

            return new() { HasNoUser = found.Count == 0, UserId = found.Count == 1 ? found[0] : null };
        } catch (BoldUnavailableException exception) {
            logger.LogWarning(exception, "Bold could not be asked whether the requester has an account; the request is let through ({FailureCategory}, status {BoldStatus}, code {BoldErrorCode})",
                exception.Category, exception.ProviderStatus, exception.ProviderCode);
            return new() { HasNoUser = false };
        }
    }
}

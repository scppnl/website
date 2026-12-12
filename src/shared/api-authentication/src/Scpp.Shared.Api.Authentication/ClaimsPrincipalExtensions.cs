using System.Security.Claims;

namespace Scpp.Shared.Api.Authentication;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The signed-in user's e-mail address in lowercase, from the token and never from a request body; null when the token names none.
    /// </summary>
    public static string? EmailAddress(this ClaimsPrincipal user) =>
        user.FindFirstValue(BearerPolicies.EmailClaim) is { Length: > 0 } email ? email.ToLowerInvariant() : null;
}

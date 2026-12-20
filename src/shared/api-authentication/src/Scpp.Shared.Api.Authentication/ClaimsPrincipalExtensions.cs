using System.Security.Claims;

namespace Scpp.Shared.Api.Authentication;

public static class ClaimsPrincipalExtensions
{
    /// <summary>Taken from the token and never from a request body.</summary>
    public static string? EmailAddress(this ClaimsPrincipal user) =>
        user.FindFirstValue(BearerPolicies.EmailClaim) is { Length: > 0 } email ? email.ToLowerInvariant() : null;
}

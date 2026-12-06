using System.Security.Claims;
using Scpp.Foundation.Access.Api.Storage;

namespace Scpp.Foundation.Access.Api.Authentication;

internal static class AccessUserExtensions
{
    /// <summary>
    /// The signed-in user as a person: the e-mail address in lowercase and the name, both from the token and never from a
    /// request body. Null when the token names no e-mail address.
    /// </summary>
    internal static AccessRequestPerson? ToPerson(this ClaimsPrincipal user)
    {
        if (user.FindFirstValue(AccessPolicies.EmailClaim) is not { Length: > 0 } email) {
            return null;
        }

        var name = user.FindFirstValue("name");
        return new(email.ToLowerInvariant(), string.IsNullOrEmpty(name) ? null : name);
    }
}

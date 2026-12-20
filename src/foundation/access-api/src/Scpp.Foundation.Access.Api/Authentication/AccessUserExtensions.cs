using System.Security.Claims;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Shared.Api.Authentication;

namespace Scpp.Foundation.Access.Api.Authentication;

internal static class AccessUserExtensions
{
    /// <summary>Both the e-mail address and the name come from the token and never from a request body.</summary>
    internal static AccessRequestPerson? ToPerson(this ClaimsPrincipal user)
    {
        if (user.EmailAddress() is not { } email) {
            return null;
        }

        var name = user.FindFirstValue("name");
        return new(email, string.IsNullOrEmpty(name) ? null : name);
    }
}

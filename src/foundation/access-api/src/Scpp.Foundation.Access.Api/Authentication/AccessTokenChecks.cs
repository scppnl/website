using Microsoft.IdentityModel.JsonWebTokens;

namespace Scpp.Foundation.Access.Api.Authentication;

/// <summary>
/// What a token must have on top of a valid signature, issuer, audience and lifetime: the shape the auth API always issues.
/// A token that lacks any of it did not come from the auth API, even if something made its signature verify.
/// </summary>
internal static class AccessTokenChecks
{
    /// <summary>The longest a token may live (<c>exp</c> minus <c>iat</c>). Equals the auth API's token lifetime.</summary>
    internal static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(5);

    /// <summary>The same tolerance the signature validation uses for the clock.</summary>
    internal static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

    /// <summary>The reason a validated token is refused, as a category that is safe to log; null when the token is acceptable.</summary>
    internal static string? Refusal(JsonWebToken token, DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(token.Subject)) {
            return "missing-subject";
        }

        if (string.IsNullOrEmpty(token.Id)) {
            return "missing-token-id";
        }

        if (string.IsNullOrEmpty(token.Kid)) {
            return "missing-key-id";
        }

        if (token.Audiences.Count() != 1) {
            return "audience-count";
        }

        if (token.IssuedAt == DateTime.MinValue) {
            return "missing-issued-at";
        }

        var issuedAt = new DateTimeOffset(token.IssuedAt, TimeSpan.Zero);
        if (issuedAt > now + ClockSkew) {
            return "issued-in-the-future";
        }

        return token.ValidTo - token.IssuedAt > MaxLifetime ? "lifetime-too-long" : null;
    }
}

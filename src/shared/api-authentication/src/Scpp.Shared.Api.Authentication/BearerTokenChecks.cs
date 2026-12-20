using Microsoft.IdentityModel.JsonWebTokens;

namespace Scpp.Shared.Api.Authentication;

/// <summary>A token that lacks any of it did not come from the auth API, even if something made its signature verify.</summary>
internal static class BearerTokenChecks
{
    /// <summary>Equals the auth API's token lifetime.</summary>
    internal static readonly TimeSpan MaxLifetime = TimeSpan.FromMinutes(5);

    /// <summary>The same tolerance the signature validation uses for the clock.</summary>
    internal static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(1);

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

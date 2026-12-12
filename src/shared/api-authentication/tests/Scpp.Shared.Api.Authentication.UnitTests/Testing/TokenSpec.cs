namespace Scpp.Shared.Api.Authentication.UnitTests.Testing;

/// <summary>What a test token states. The defaults are a valid token of a plain signed-in user; tests change one thing.</summary>
internal sealed record TokenSpec
{
    internal const string DefaultKeyId = "<id of the signing key>";

    internal string Issuer { get; init; } = AuthTestHost.Issuer;
    internal string Audience { get; init; } = AuthTestHost.Audience;
    internal string Type { get; init; } = "at+jwt";
    internal string? Subject { get; init; } = "1234567890";

    /// <summary>The <c>jti</c>; the auth API gives every token one.</summary>
    internal string? TokenId { get; init; } = "0b0e2f4a6c8d4f1e9a3b5c7d9e1f2a3b";

    /// <summary>A second audience next to <see cref="Audience"/>; the auth API issues exactly one.</summary>
    internal string? ExtraAudience { get; init; }

    /// <summary>The <c>kid</c> header: <see cref="DefaultKeyId"/> for the id of the signing key, null for none.</summary>
    internal string? KeyId { get; init; } = DefaultKeyId;

    /// <summary>When the token was issued, relative to now; the <see cref="NotBefore"/> when not given.</summary>
    internal TimeSpan? IssuedAt { get; init; }

    /// <summary>Header values a forger might add to point the validator at a key of their own.</summary>
    internal bool EmbedsItsOwnKey { get; init; }
    internal string? Email { get; init; } = "member@scpp.nl";

    /// <summary>The display name; the auth API leaves the claim out when the account has none.</summary>
    internal string? Name { get; init; }
    internal IReadOnlyList<string> Permissions { get; init; } = [];
    internal TimeSpan NotBefore { get; init; } = TimeSpan.FromSeconds(-1);
    internal TimeSpan Lifetime { get; init; } = TimeSpan.FromMinutes(5);
    internal bool SignedWithPublishedKey { get; init; } = true;
}

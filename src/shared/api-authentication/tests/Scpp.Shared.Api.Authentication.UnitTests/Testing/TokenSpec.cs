namespace Scpp.Shared.Api.Authentication.UnitTests.Testing;

internal sealed record TokenSpec
{
    internal const string DefaultKeyId = "<id of the signing key>";

    internal string Issuer { get; init; } = AuthTestHost.Issuer;
    internal string Audience { get; init; } = AuthTestHost.Audience;
    internal string Type { get; init; } = "at+jwt";
    internal string? Subject { get; init; } = "1234567890";

    internal string? TokenId { get; init; } = "0b0e2f4a6c8d4f1e9a3b5c7d9e1f2a3b";

    internal string? ExtraAudience { get; init; }

    internal string? KeyId { get; init; } = DefaultKeyId;

    internal TimeSpan? IssuedAt { get; init; }

    internal bool EmbedsItsOwnKey { get; init; }
    internal string? Email { get; init; } = "member@scpp.nl";

    internal string? Name { get; init; }
    internal IReadOnlyList<string> Permissions { get; init; } = [];
    internal TimeSpan NotBefore { get; init; } = TimeSpan.FromSeconds(-1);
    internal TimeSpan Lifetime { get; init; } = TimeSpan.FromMinutes(5);
    internal bool SignedWithPublishedKey { get; init; } = true;
}

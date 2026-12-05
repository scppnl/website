namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>What a test token states. The defaults are a valid token of a plain signed-in user; tests change one thing.</summary>
internal sealed record TokenSpec
{
    internal string Issuer { get; init; } = AccessTestHost.Issuer;
    internal string Audience { get; init; } = AccessTestHost.Audience;
    internal string Type { get; init; } = "at+jwt";
    internal string Subject { get; init; } = "1234567890";
    internal string Email { get; init; } = "member@scpp.nl";
    internal IReadOnlyList<string> Permissions { get; init; } = [];
    internal TimeSpan NotBefore { get; init; } = TimeSpan.FromSeconds(-1);
    internal TimeSpan Lifetime { get; init; } = TimeSpan.FromMinutes(5);
    internal bool SignedWithPublishedKey { get; init; } = true;
}

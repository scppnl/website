using Microsoft.IdentityModel.Tokens;

namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

public sealed record IdTokenClaims
{
    public string Subject { get; init; } = "1234567890";
    public string Email { get; init; } = "member@scpp.nl";
    public bool EmailVerified { get; init; } = true;
    public string? HostedDomain { get; init; } = "scpp.nl";
    public string? Name { get; init; } = "Jan Jansen";

    public string? Nonce { get; init; }
    public string Issuer { get; init; } = "https://accounts.google.com";
    public string Audience { get; init; } = AuthTestHost.ClientId;
    public string? AuthorizedParty { get; init; }

    public DateTimeOffset? ExpiresAt { get; init; }

    public DateTimeOffset? IssuedAt { get; init; }

    public bool OmitIssuedAt { get; init; }
    public string Algorithm { get; init; } = SecurityAlgorithms.RsaSha256;
    public TestSigningKey SigningKey { get; init; } = TestSigningKey.Primary;
}

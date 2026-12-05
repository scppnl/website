using Scpp.Foundation.Auth.Api.Sessions;

namespace Scpp.Foundation.Auth.Api.Tokens;

/// <summary>What an access token states about its user, and for how long.</summary>
internal sealed record AccessTokenGrant(
    SessionPayload Session,
    IReadOnlyList<string> Permissions,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt);

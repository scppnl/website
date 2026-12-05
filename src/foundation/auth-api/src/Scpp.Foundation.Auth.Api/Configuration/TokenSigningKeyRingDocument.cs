namespace Scpp.Foundation.Auth.Api.Configuration;

/// <summary>JSON shape of the <c>AUTH_TOKEN_SIGNING_KEYS</c> secret.</summary>
internal sealed class TokenSigningKeyRingDocument
{
    public string? ActiveKeyId { get; init; }
    public Dictionary<string, string>? Keys { get; init; }
}

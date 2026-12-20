namespace Scpp.Foundation.Auth.Api.Configuration;

internal sealed class TokenSigningKeyRingDocument
{
    public string? ActiveKeyId { get; init; }
    public Dictionary<string, string>? Keys { get; init; }
}

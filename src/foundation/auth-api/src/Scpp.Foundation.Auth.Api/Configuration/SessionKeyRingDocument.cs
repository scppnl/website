namespace Scpp.Foundation.Auth.Api.Configuration;

internal sealed class SessionKeyRingDocument
{
    public string? ActiveKeyId { get; init; }
    public Dictionary<string, string>? Keys { get; init; }
}

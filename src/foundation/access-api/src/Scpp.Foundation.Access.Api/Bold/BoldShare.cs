namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>A share as <c>GET /v2/shares</c> lists it; only what recognizing the API's own shares needs.</summary>
internal sealed class BoldShare
{
    public long Id { get; init; }

    /// <summary>The id the API gave the share when it made it; missing on shares made elsewhere.</summary>
    public string? ExternalId { get; init; }
}

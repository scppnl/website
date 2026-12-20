namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>A share as <c>GET /v2/shares</c> lists it; only what recognizing this API's own shares and taking one over needs.</summary>
internal sealed class BoldShare
{
    public long Id { get; init; }

    /// <summary>The key reference the API gave the share when it made it; missing on shares made elsewhere.</summary>
    public string? ExternalId { get; init; }

    /// <summary>The link of the share, when it has one. It opens a door: never logged.</summary>
    public string? WebKey { get; init; }
}

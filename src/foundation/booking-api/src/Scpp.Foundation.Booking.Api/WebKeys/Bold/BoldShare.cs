namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

internal sealed class BoldShare
{
    public long Id { get; init; }

    /// <summary>Missing on shares made elsewhere.</summary>
    public string? ExternalId { get; init; }

    /// <summary>It opens a door: never logged.</summary>
    public string? WebKey { get; init; }
}

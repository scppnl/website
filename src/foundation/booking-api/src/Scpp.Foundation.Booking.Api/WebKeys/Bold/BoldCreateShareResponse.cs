namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>The <see cref="WebKey"/> opens a door: it is never logged.</summary>
internal sealed class BoldCreateShareResponse
{
    public long ShareId { get; init; }

    public string? WebKey { get; init; }
}

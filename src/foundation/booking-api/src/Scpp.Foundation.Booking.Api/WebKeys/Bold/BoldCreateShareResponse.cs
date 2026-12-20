namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>The answer of <c>POST /v2/shares</c>. The <see cref="WebKey"/> opens a door: it is never logged.</summary>
internal sealed class BoldCreateShareResponse
{
    public long ShareId { get; init; }

    public string? WebKey { get; init; }
}

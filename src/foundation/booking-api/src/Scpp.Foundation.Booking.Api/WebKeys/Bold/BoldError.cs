namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>The error body of a Bold answer; only its code is read. Bold's documented error bodies carry the same code twice.</summary>
internal sealed class BoldError
{
    public string? Code { get; init; }

    public string? ErrorCode { get; init; }
}

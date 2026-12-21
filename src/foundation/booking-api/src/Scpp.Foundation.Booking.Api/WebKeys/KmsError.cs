namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class KmsError
{
    public string? Status { get; init; }
    public KmsErrorDetail[]? Details { get; init; }
}

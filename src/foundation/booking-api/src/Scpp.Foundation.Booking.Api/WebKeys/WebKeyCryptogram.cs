namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class WebKeyCryptogram
{
    public string? Plaintext { get; init; }
    public string? Ciphertext { get; init; }
    public string? AdditionalAuthenticatedData { get; init; }
}

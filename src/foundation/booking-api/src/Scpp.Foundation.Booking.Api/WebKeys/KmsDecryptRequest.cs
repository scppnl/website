namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class KmsDecryptRequest
{
    public required string Ciphertext { get; init; }
    public required string AdditionalAuthenticatedData { get; init; }
}

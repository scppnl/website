namespace Scpp.Foundation.Booking.Api.WebKeys;

internal sealed class KmsEncryptRequest
{
    public required string Plaintext { get; init; }
    public required string AdditionalAuthenticatedData { get; init; }
}

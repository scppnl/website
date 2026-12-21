namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>Google's error body. Only the status and the violated field names are read; the message and descriptions can echo the request.</summary>
internal sealed class KmsErrorResponse
{
    public KmsError? Error { get; init; }
}

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>Who a share is for: one existing user.</summary>
internal sealed class BoldShareReceiverRequest
{
    public required long UserId { get; init; }
}

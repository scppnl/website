namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>Only the id is read: an answer can carry an invitation and its token, which are never kept or logged.</summary>
internal sealed class BoldCreateUserResponse
{
    public long UserId { get; init; }
}

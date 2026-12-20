namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>Keep the last attempted provider reference until revocation is confirmed.</summary>
internal sealed record WebKeyRecord
{
    public string? DesiredReference { get; init; }
    public string? ProviderReference { get; init; }

    /// <summary>The provider's own id of the share, so that revoking does not depend on finding it by reference.</summary>
    public long? ProviderShareId { get; init; }

    /// <summary>The provider's temporary user of the reservation. Saved before the share is made, so a share whose answer is lost can still be found through it.</summary>
    public long? ProviderUserId { get; init; }
    public string? EncryptedUrl { get; init; }
    public IReadOnlyList<WebKeyPeriod>? Periods { get; init; }
    public string Status { get; init; } = "pending";
    public string EmailStatus { get; init; } = "pending";
    public DateTimeOffset? ClaimUntil { get; init; }
}

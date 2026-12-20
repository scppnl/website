namespace Scpp.Foundation.Booking.Api.WebKeys;

/// <summary>Keep the last attempted provider reference until revocation is confirmed.</summary>
internal sealed record WebKeyRecord
{
    public string? DesiredReference { get; init; }
    public string? ProviderReference { get; init; }
    public string? EncryptedUrl { get; init; }
    public IReadOnlyList<WebKeyPeriod>? Periods { get; init; }
    public string Status { get; init; } = "pending";
    public string EmailStatus { get; init; } = "pending";
    public DateTimeOffset? ClaimUntil { get; init; }
    public DateTimeOffset? RetryAfter { get; init; }
}

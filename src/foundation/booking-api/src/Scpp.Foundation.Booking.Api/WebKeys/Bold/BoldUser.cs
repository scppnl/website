namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>A listed user; the name and contact details are not read.</summary>
internal sealed class BoldUser
{
    public long Id { get; init; }

    /// <summary>Missing on users made elsewhere.</summary>
    public string? ExternalId { get; init; }
}

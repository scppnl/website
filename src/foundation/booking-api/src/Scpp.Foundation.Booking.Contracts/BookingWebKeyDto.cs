using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>Managers see access status in the list. Only a detail response can carry a URL.</summary>
public sealed class BookingWebKeyDto
{
    public bool Enabled { get; init; }
    public required string Status { get; init; }
    public required string EmailStatus { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Doors { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<BookingWebKeyPeriodDto>? Periods { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Url { get; init; }
}

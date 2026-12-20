using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

public sealed class BookingStatusChangeDto
{
    public required string By { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset At { get; init; }

    public required string Comment { get; init; }

    public required bool Notified { get; init; }
}

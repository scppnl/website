using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>The latest change of a booking's status, by a manager: a change or an undo.</summary>
public sealed class BookingStatusChangeDto
{
    /// <summary>The manager's e-mail address, from their token.</summary>
    public required string By { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset At { get; init; }

    public required string Comment { get; init; }

    /// <summary>True when the mail to the renter was accepted by Gmail; false when none was asked for or it failed.</summary>
    public required bool Notified { get; init; }
}

using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Contracts;

/// <summary>
/// Reads and writes an enum as its string name only. The default converter also accepts numbers, so <c>7</c> would pass as a
/// value the contract never offered.
/// </summary>
public sealed class StrictStringEnumConverter<TEnum> : JsonStringEnumConverter<TEnum>
    where TEnum : struct, Enum
{
    public StrictStringEnumConverter()
        : base(null, false)
    {
    }
}

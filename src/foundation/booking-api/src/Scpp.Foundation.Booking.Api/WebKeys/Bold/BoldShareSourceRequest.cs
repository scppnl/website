using System.Text.Json.Serialization;

namespace Scpp.Foundation.Booking.Api.WebKeys.Bold;

/// <summary>Bold takes exactly one of a device and a device group.</summary>
internal sealed class BoldShareSourceRequest
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DeviceId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DeviceGroupId { get; init; }
}

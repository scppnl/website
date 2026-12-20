using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

[JsonConverter(typeof(StrictStringEnumConverter<AccessLockId>))]
public enum AccessLockId
{
    [JsonStringEnumMemberName("voordeur-grote-gebouw")]
    FrontDoorLargeBuilding,

    [JsonStringEnumMemberName("voordeur-kleine-gebouw")]
    FrontDoorSmallBuilding,

    [JsonStringEnumMemberName("magazijn-binnendeur")]
    WarehouseInnerDoor,

    [JsonStringEnumMemberName("magazijn-buitendeur")]
    WarehouseOuterDoor,
}

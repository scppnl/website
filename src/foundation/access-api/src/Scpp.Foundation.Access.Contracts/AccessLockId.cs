using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>A lock a member can ask access to. The JSON value is the id the foundation site's form uses.</summary>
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

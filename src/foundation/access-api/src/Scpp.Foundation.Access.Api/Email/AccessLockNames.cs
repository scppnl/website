using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Email;

/// <summary>The locks as people know them, the names the foundation site shows.</summary>
internal static class AccessLockNames
{
    internal static string Of(AccessLockId id) => id switch
    {
        AccessLockId.FrontDoorLargeBuilding => "Voordeur grote gebouw",
        AccessLockId.FrontDoorSmallBuilding => "Voordeur kleine gebouw",
        AccessLockId.WarehouseInnerDoor => "Magazijn binnendeur",
        AccessLockId.WarehouseOuterDoor => "Magazijn buitendeur",
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "A lock without a name."),
    };

    internal static string List(IEnumerable<AccessLockId> ids) => string.Join(", ", ids.Select(Of));
}

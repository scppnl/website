using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Scpp.Foundation.Access.Api.Storage;

internal static class EnumWireName
{
    /// <summary>The name an enum value has in JSON (for example <c>voordeur-grote-gebouw</c>), so storage and the API agree.</summary>
    internal static string Of<TEnum>(TEnum value, JsonTypeInfo<TEnum> typeInfo)
        where TEnum : struct, Enum =>
        JsonSerializer.SerializeToElement(value, typeInfo).GetString()!;
}

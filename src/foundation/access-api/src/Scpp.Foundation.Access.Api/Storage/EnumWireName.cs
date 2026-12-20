using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Scpp.Foundation.Access.Api.Storage;

internal static class EnumWireName
{
    /// <summary>So storage and the API agree.</summary>
    internal static string Of<TEnum>(TEnum value, JsonTypeInfo<TEnum> typeInfo)
        where TEnum : struct, Enum =>
        JsonSerializer.SerializeToElement(value, typeInfo).GetString()!;

    internal static bool TryParse<TEnum>(string? name, JsonTypeInfo<TEnum> typeInfo, out TEnum value)
        where TEnum : struct, Enum
    {
        value = default;
        if (name is null) {
            return false;
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStringValue(name);
        }

        try {
            value = JsonSerializer.Deserialize(buffer.WrittenSpan, typeInfo);
            return true;
        } catch (JsonException) {
            return false;
        }
    }
}

using System.Text.Json.Serialization;

namespace Scpp.Shared.Firestore.UnitTests;

[JsonConverter(typeof(JsonStringEnumConverter<Colour>))]
internal enum Colour
{
    [JsonStringEnumMemberName("red")]
    Red,
}

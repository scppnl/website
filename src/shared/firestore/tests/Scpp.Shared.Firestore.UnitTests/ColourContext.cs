using System.Text.Json.Serialization;

namespace Scpp.Shared.Firestore.UnitTests;

[JsonSerializable(typeof(Colour))]
internal sealed partial class ColourContext : JsonSerializerContext;

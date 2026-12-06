using System.Text.Json.Serialization;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Widget))]
[JsonSerializable(typeof(ApiResponse<Widget>))]
[JsonSerializable(typeof(ApiResponse<Widget[]>))]
public sealed partial class TestJsonContext : JsonSerializerContext;

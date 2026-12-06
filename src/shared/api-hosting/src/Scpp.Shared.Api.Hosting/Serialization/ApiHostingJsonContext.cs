using System.Text.Json.Serialization;
using Scpp.Shared.Api.Hosting.Google;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Shared.Api.Hosting.Serialization;

/// <summary>The serialization the library does itself: responses without data, and the metadata server's token reply.</summary>
[JsonSerializable(typeof(ApiResponse<ApiNoData>))]
[JsonSerializable(typeof(MetadataTokenResponse))]
internal sealed partial class ApiHostingJsonContext : JsonSerializerContext;

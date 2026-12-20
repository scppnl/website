using System.Text.Json.Serialization;

namespace Scpp.Shared.Api.Hosting.Responses;

/// <summary><c>data</c> and <c>error</c> are both written, so a client can rely on the keys being there.</summary>
public sealed class ApiResponse<T>
{
    [JsonPropertyName("data")]
    public T? Data { get; init; }

    [JsonPropertyName("error")]
    public ApiError? Error { get; init; }

    [JsonPropertyName("trace")]
    public required ApiTrace Trace { get; init; }
}

using System.Text.Json.Serialization;

namespace Scpp.Shared.Api.Hosting.Responses;

/// <summary>
/// The body of every JSON response of every API: the data when it worked, the error when it did not, and always the trace.
/// <c>data</c> and <c>error</c> are both written, so a client can rely on the keys being there.
/// </summary>
/// <typeparam name="T">The kind of data the endpoint returns.</typeparam>
public sealed class ApiResponse<T>
{
    [JsonPropertyName("data")]
    public T? Data { get; init; }

    [JsonPropertyName("error")]
    public ApiError? Error { get; init; }

    [JsonPropertyName("trace")]
    public required ApiTrace Trace { get; init; }
}

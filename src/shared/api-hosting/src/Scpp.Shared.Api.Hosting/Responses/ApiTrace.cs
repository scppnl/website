using System.Text.Json.Serialization;

namespace Scpp.Shared.Api.Hosting.Responses;

/// <summary>So a report of a problem can be found in the traces and the logs.</summary>
public sealed class ApiTrace
{
    [JsonPropertyName("traceId")]
    public required string TraceId { get; init; }
}

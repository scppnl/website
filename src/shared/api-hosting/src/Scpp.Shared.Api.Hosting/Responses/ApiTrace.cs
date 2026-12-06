using System.Text.Json.Serialization;

namespace Scpp.Shared.Api.Hosting.Responses;

/// <summary>The trace a response belongs to, so a report of a problem can be found in the traces and the logs.</summary>
public sealed class ApiTrace
{
    /// <summary>The W3C trace id: 32 lowercase hexadecimal characters.</summary>
    [JsonPropertyName("traceId")]
    public required string TraceId { get; init; }
}

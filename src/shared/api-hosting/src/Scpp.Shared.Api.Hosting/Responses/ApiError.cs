using System.Text.Json.Serialization;

namespace Scpp.Shared.Api.Hosting.Responses;

/// <summary>Why a request failed, in the same shape for every API and every kind of failure.</summary>
public sealed class ApiError
{
    /// <summary>The HTTP status code of the response.</summary>
    [JsonPropertyName("status")]
    public required int Status { get; init; }

    /// <summary>A stable, lowercase, hyphenated code that clients can branch on; see <see cref="ApiErrorCodes"/>.</summary>
    [JsonPropertyName("code")]
    public required string Code { get; init; }

    /// <summary>A sentence that can be shown to a person. It never contains personal data or exception details.</summary>
    [JsonPropertyName("message")]
    public required string Message { get; init; }

    /// <summary>For invalid input: what is wrong, per field. Absent for every other failure.</summary>
    [JsonPropertyName("fields")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string[]>? Fields { get; init; }
}

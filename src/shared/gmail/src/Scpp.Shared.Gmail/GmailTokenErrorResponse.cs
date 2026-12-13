using System.Text.Json.Serialization;

namespace Scpp.Shared.Gmail;

/// <summary>
/// What Google's token endpoint answers to a refused refresh. Only the fixed <c>error</c> code is read: <c>error_description</c>
/// is free text and is never kept.
/// </summary>
internal sealed class GmailTokenErrorResponse
{
    [JsonPropertyName("error")]
    public string? Error { get; init; }
}

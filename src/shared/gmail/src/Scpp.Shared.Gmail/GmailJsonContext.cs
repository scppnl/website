using System.Text.Json.Serialization;

namespace Scpp.Shared.Gmail;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(GmailCredentials))]
[JsonSerializable(typeof(GmailTokenResponse))]
[JsonSerializable(typeof(GmailTokenErrorResponse))]
[JsonSerializable(typeof(GmailSendRequest))]
[JsonSerializable(typeof(GmailSendResponse))]
internal partial class GmailJsonContext : JsonSerializerContext;

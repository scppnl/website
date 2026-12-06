using System.Text.Json.Serialization;
using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.Google;
using Scpp.Foundation.Auth.Api.Sessions;
using Scpp.Foundation.Auth.Api.Tokens;
using Scpp.Foundation.Auth.Contracts;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Foundation.Auth.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ApiResponse<SessionResponseDto>))]
[JsonSerializable(typeof(ApiResponse<TokenResponseDto>))]
[JsonSerializable(typeof(JwksDto))]
[JsonSerializable(typeof(GoogleTokenResponse))]
[JsonSerializable(typeof(MetadataTokenResponse))]
[JsonSerializable(typeof(GroupLookupResponse))]
[JsonSerializable(typeof(GroupResponse))]
[JsonSerializable(typeof(MembershipsPage))]
[JsonSerializable(typeof(GoogleErrorResponse))]
[JsonSerializable(typeof(FlowPayload))]
[JsonSerializable(typeof(SessionPayload))]
[JsonSerializable(typeof(SessionKeyRingDocument))]
[JsonSerializable(typeof(TokenSigningKeyRingDocument))]
internal partial class AuthJsonContext : JsonSerializerContext;

using System.Text.Json.Serialization;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Foundation.Access.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SubmitAccessRequestDto))]
[JsonSerializable(typeof(AccessRequestDecisionDto))]
[JsonSerializable(typeof(ApiResponse<AccessRequestDto>))]
[JsonSerializable(typeof(ApiResponse<AccessRequestDto[]>))]
[JsonSerializable(typeof(AccessLockId))]
[JsonSerializable(typeof(AccessHistoryEvent))]
[JsonSerializable(typeof(AccessRequestStatus))]
[JsonSerializable(typeof(AccessDecisionOutcome))]
[JsonSerializable(typeof(MetadataTokenResponse))]
internal partial class AccessJsonContext : JsonSerializerContext;

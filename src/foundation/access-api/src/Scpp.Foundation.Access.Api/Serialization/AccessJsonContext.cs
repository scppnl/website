using System.Text.Json.Serialization;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Foundation.Access.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SubmitAccessRequestDto))]
[JsonSerializable(typeof(AccessRequestDecisionDto))]
[JsonSerializable(typeof(ApiResponse<AccessRequestDto>))]
[JsonSerializable(typeof(ApiResponse<AccessRequestDto[]>))]
[JsonSerializable(typeof(ApiResponse<BlockedPeriodsDto>))]
[JsonSerializable(typeof(AccessLockId))]
[JsonSerializable(typeof(AccessHistoryEvent))]
[JsonSerializable(typeof(AccessRequestStatus))]
[JsonSerializable(typeof(AccessDecisionOutcome))]
[JsonSerializable(typeof(AccessLockShareState))]
[JsonSerializable(typeof(MetadataTokenResponse))]
[JsonSerializable(typeof(BoldCredentials))]
[JsonSerializable(typeof(BoldUser[]))]
[JsonSerializable(typeof(BoldShare[]))]
[JsonSerializable(typeof(BoldError))]
[JsonSerializable(typeof(BoldCreateShareRequest))]
[JsonSerializable(typeof(BoldCreateShareResponse))]
internal partial class AccessJsonContext : JsonSerializerContext;

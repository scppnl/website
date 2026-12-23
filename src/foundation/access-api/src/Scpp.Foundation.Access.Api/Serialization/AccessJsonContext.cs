using System.Text.Json.Serialization;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Hosting.Responses;

namespace Scpp.Foundation.Access.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SubmitAccessRequestDto))]
[JsonSerializable(typeof(AccessRequestDecisionDto))]
[JsonSerializable(typeof(ApiResponse<AccessRequestDto>))]
[JsonSerializable(typeof(ApiResponse<SubmittedAccessRequestDto>))]
[JsonSerializable(typeof(ApiResponse<AccessRequestDto[]>))]
[JsonSerializable(typeof(ApiResponse<BlockedPeriodsDto>))]
[JsonSerializable(typeof(AccessPolicyRulesDto))]
[JsonSerializable(typeof(AccessPolicyMode))]
[JsonSerializable(typeof(ApiResponse<AccessPolicyDto>))]
[JsonSerializable(typeof(ApiResponse<AccessPolicyDto[]>))]
[JsonSerializable(typeof(AccessLockId))]
[JsonSerializable(typeof(AccessRequestCategory))]
[JsonSerializable(typeof(AccessHistoryEvent))]
[JsonSerializable(typeof(AccessRequestStatus))]
[JsonSerializable(typeof(AccessDecisionOutcome))]
[JsonSerializable(typeof(AccessLockShareState))]
[JsonSerializable(typeof(BoldCredentials))]
[JsonSerializable(typeof(BoldUser[]))]
[JsonSerializable(typeof(BoldShare[]))]
[JsonSerializable(typeof(BoldError))]
[JsonSerializable(typeof(BoldCreateShareRequest))]
[JsonSerializable(typeof(BoldCreateShareResponse))]
internal partial class AccessJsonContext : JsonSerializerContext;

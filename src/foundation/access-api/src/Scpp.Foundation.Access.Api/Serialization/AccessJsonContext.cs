using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Scpp.Foundation.Access.Api.Google;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SubmitAccessRequestDto))]
[JsonSerializable(typeof(AccessRequestDecisionDto))]
[JsonSerializable(typeof(AccessRequestDto))]
[JsonSerializable(typeof(AccessRequestDto[]))]
[JsonSerializable(typeof(AccessLockId))]
[JsonSerializable(typeof(AccessHistoryEvent))]
[JsonSerializable(typeof(AccessRequestStatus))]
[JsonSerializable(typeof(AccessDecisionOutcome))]
[JsonSerializable(typeof(MetadataTokenResponse))]
[JsonSerializable(typeof(HttpValidationProblemDetails))]
[JsonSerializable(typeof(ProblemDetails))]
internal partial class AccessJsonContext : JsonSerializerContext;

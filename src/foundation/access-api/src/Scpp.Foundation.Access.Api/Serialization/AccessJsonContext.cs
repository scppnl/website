using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SubmitAccessRequestDto))]
[JsonSerializable(typeof(AccessRequestDecisionDto))]
[JsonSerializable(typeof(AccessRequestDto))]
[JsonSerializable(typeof(AccessRequestDto[]))]
[JsonSerializable(typeof(HttpValidationProblemDetails))]
[JsonSerializable(typeof(ProblemDetails))]
internal partial class AccessJsonContext : JsonSerializerContext;

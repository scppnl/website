using System.Text.Json.Serialization;
using Scpp.Shared.Contact.Models;

namespace Scpp.Shared.Contact.Api.Serialization;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ContactRequest))]
internal partial class ContactJsonContext : JsonSerializerContext;

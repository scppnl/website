using System.Text.Json.Serialization;

namespace Scpp.Shared.GoogleGroups;

[JsonSerializable(typeof(MetadataTokenResponse))]
[JsonSerializable(typeof(GroupLookupResponse))]
[JsonSerializable(typeof(GroupResponse))]
[JsonSerializable(typeof(MembershipsPage))]
[JsonSerializable(typeof(GoogleErrorResponse))]
internal sealed partial class GoogleGroupsJsonContext : JsonSerializerContext;

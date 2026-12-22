using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>What happens to a new request in a category.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<AccessPolicyMode>))]
public enum AccessPolicyMode
{
    [JsonStringEnumMemberName("auto")]
    Auto,

    [JsonStringEnumMemberName("review")]
    Review,

    [JsonStringEnumMemberName("block")]
    Block,
}

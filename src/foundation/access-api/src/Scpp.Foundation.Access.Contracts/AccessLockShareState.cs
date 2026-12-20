using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

[JsonConverter(typeof(StrictStringEnumConverter<AccessLockShareState>))]
public enum AccessLockShareState
{
    [JsonStringEnumMemberName("granted")]
    Granted,

    [JsonStringEnumMemberName("removed")]
    Removed,

    [JsonStringEnumMemberName("failed")]
    Failed,
}

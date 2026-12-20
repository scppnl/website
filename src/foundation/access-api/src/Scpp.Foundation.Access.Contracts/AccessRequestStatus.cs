using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

[JsonConverter(typeof(StrictStringEnumConverter<AccessRequestStatus>))]
public enum AccessRequestStatus
{
    [JsonStringEnumMemberName("pending")]
    Pending,

    [JsonStringEnumMemberName("approved")]
    Approved,

    [JsonStringEnumMemberName("rejected")]
    Rejected,
}

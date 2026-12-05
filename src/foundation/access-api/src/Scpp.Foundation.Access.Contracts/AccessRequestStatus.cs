using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>Where an access request stands. A request is pending until a manager decides.</summary>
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

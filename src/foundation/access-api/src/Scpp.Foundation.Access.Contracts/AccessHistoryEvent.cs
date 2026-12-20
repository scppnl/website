using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

[JsonConverter(typeof(StrictStringEnumConverter<AccessHistoryEvent>))]
public enum AccessHistoryEvent
{
    [JsonStringEnumMemberName("submitted")]
    Submitted,

    [JsonStringEnumMemberName("approved")]
    Approved,

    [JsonStringEnumMemberName("rejected")]
    Rejected,

    [JsonStringEnumMemberName("withdrawn")]
    Withdrawn,
}

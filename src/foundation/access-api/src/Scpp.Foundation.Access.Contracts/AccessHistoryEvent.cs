using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>What happened to a request, as recorded in its history.</summary>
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

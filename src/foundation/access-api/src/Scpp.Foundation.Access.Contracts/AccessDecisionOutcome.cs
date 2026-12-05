using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>What a manager can decide. Going back to pending is done by withdrawing the decision.</summary>
[JsonConverter(typeof(StrictStringEnumConverter<AccessDecisionOutcome>))]
public enum AccessDecisionOutcome
{
    [JsonStringEnumMemberName("approved")]
    Approved,

    [JsonStringEnumMemberName("rejected")]
    Rejected,
}

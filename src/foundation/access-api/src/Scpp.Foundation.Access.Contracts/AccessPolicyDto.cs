using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>The rules of one category, see <see cref="AccessPolicyRulesDto"/>.</summary>
public sealed class AccessPolicyDto
{
    public required AccessRequestCategory Category { get; init; }

    public required AccessPolicyMode Mode { get; init; }

    public required IReadOnlyList<string> Groups { get; init; }

    public required int? MonthlyLimit { get; init; }

    public required IReadOnlyList<int> Days { get; init; }

    public required int Start { get; init; }

    public required int End { get; init; }

    public required int MaximumDuration { get; init; }

    public required IReadOnlyList<AccessLockId> Locks { get; init; }

    public required bool AllowOvernight { get; init; }

    /// <summary>Opaque: compare, never parse. <c>unsaved</c> for a category nobody has saved, which holds the default rules.</summary>
    public required string Revision { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? UpdatedAt { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessRequestPersonDto? UpdatedBy { get; init; }
}

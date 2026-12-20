using System.Text.Json.Serialization;

namespace Scpp.Foundation.Access.Contracts;

/// <summary>It says nothing about who rents it or what.</summary>
public sealed class BlockedPeriodDto
{
    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset Start { get; init; }

    [JsonConverter(typeof(UtcInstantConverter))]
    public required DateTimeOffset End { get; init; }
}

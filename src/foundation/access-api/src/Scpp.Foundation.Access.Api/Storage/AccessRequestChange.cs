namespace Scpp.Foundation.Access.Api.Storage;

/// <summary>The request after a decision was applied to it.</summary>
internal sealed record AccessRequestChange
{
    /// <summary>The request as it should be stored.</summary>
    public required AccessRequestRecord Request { get; init; }

    /// <summary>False when the decision was already in place, so nothing needs to be written.</summary>
    public required bool Changed { get; init; }
}

namespace Scpp.Foundation.Access.Api.Storage;

internal sealed record AccessRequestChange
{
    public required AccessRequestRecord Request { get; init; }

    public required bool Changed { get; init; }
}

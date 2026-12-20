namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>Bold's documented error bodies carry the same code twice.</summary>
internal sealed class BoldError
{
    public string? Code { get; init; }

    public string? ErrorCode { get; init; }
}

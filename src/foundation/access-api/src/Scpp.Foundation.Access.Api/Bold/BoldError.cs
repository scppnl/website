namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>The error body of a Bold answer; only its code is read.</summary>
internal sealed class BoldError
{
    public string? Code { get; init; }
}

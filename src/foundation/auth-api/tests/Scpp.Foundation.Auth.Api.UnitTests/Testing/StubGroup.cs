namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

/// <summary>A group of the stubbed directory. Only security groups carry the Security label.</summary>
internal sealed class StubGroup(bool security, IEnumerable<StubMember> members)
{
    internal bool Security { get; } = security;

    internal List<StubMember> Members { get; } = [.. members];
}

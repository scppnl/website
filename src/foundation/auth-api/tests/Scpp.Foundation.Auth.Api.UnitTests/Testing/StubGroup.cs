namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

internal sealed class StubGroup(bool security, IEnumerable<StubMember> members)
{
    internal bool Security { get; } = security;

    internal List<StubMember> Members { get; } = [.. members];
}

namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

/// <summary>A member of a stubbed group: <c>USER</c> or <c>GROUP</c>, with its address.</summary>
internal sealed record StubMember(string Type, string Id)
{
    internal static StubMember User(string email) => new("USER", email);

    internal static StubMember Group(string address) => new("GROUP", address);
}

namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

internal sealed record StubMember(string Type, string Id)
{
    internal static StubMember User(string email) => new("USER", email);

    internal static StubMember Group(string address) => new("GROUP", address);
}

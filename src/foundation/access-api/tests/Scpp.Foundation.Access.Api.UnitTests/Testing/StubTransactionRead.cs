namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>A query a transaction ran and what it answered, to see at the commit whether that still holds.</summary>
internal sealed record StubTransactionRead(string Transaction, string Query, string Answer);

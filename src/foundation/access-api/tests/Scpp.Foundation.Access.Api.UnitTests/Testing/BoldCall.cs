namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>One request the API made to the stand-in for Bold.</summary>
internal sealed record BoldCall(string Method, string Path, string Query, string? Body);

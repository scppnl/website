namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal sealed record FirestoreCall(string? DocumentId, string Path, string? Authorization, string Body, string Method = "POST", string Query = "");

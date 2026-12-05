namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>A document the API tried to create in Firestore.</summary>
/// <param name="DocumentId">The <c>documentId</c> query parameter.</param>
/// <param name="Path">The request path, including the collection.</param>
/// <param name="Authorization">The whole <c>Authorization</c> header value.</param>
/// <param name="Body">The JSON document as sent.</param>
internal sealed record FirestoreCall(string? DocumentId, string Path, string? Authorization, string Body);

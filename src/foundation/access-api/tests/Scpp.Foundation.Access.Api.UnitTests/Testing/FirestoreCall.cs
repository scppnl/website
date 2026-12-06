namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>A call the API made to Firestore.</summary>
/// <param name="DocumentId">The <c>documentId</c> query parameter of a create.</param>
/// <param name="Path">The request path, including the collection.</param>
/// <param name="Authorization">The whole <c>Authorization</c> header value.</param>
/// <param name="Body">The JSON document as sent.</param>
/// <param name="Method">The HTTP method: <c>POST</c> creates a document or runs a query, <c>GET</c> reads one, <c>PATCH</c> updates one.</param>
/// <param name="Query">The query string, such as the update mask and the precondition of an update.</param>
internal sealed record FirestoreCall(string? DocumentId, string Path, string? Authorization, string Body, string Method = "POST", string Query = "");

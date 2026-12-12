namespace Scpp.Shared.Firestore.UnitTests;

internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Authorization, string? Body);

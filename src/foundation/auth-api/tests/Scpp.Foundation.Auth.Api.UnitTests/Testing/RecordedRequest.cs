namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

/// <summary>What the API sent to the stubbed metadata server.</summary>
internal sealed record RecordedRequest(string? Scopes, string? MetadataFlavor);

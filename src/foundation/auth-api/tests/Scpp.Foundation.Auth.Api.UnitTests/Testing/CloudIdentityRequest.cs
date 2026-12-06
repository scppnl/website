namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

/// <summary>What the API sent to the stubbed Cloud Identity API. <paramref name="Target"/> is the group address (lookup) or resource name.</summary>
internal sealed record CloudIdentityRequest(CloudIdentityCall Call, string Target, string? PageToken, string? Authorization, string Url);

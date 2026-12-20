namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

internal sealed record CloudIdentityRequest(CloudIdentityCall Call, string Target, string? PageToken, string? Authorization, string Url);

namespace Scpp.Foundation.Auth.Api.Google;

internal sealed record CachedAccessToken(string Value, DateTimeOffset ValidUntil);

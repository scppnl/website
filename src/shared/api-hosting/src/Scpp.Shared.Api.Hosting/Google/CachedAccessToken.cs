namespace Scpp.Shared.Api.Hosting.Google;

internal sealed record CachedAccessToken(string Value, DateTimeOffset ValidUntil);

namespace Scpp.Shared.GoogleGroups;

internal sealed record CachedAccessToken(string Value, DateTimeOffset ValidUntil);

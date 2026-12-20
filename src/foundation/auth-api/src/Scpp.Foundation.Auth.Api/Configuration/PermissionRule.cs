namespace Scpp.Foundation.Auth.Api.Configuration;

internal sealed record PermissionRule(string Name, IReadOnlySet<string> Groups);

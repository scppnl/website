namespace Scpp.Foundation.Auth.Api.Access;

internal sealed record GroupMembershipEntry(IReadOnlySet<string> Groups, DateTimeOffset FetchedAt);

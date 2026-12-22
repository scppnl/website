using Scpp.Shared.GoogleGroups;

namespace Scpp.Foundation.Access.Api.Policies;

/// <summary>Whether the groups a manager chose can approve anything, asked of Google when an automatic rule is saved.</summary>
internal sealed class PolicyGroupCheck(GoogleGroupsClient groups)
{
    /// <summary>The addresses that cannot, under the field key of the reason. Empty when all can.</summary>
    /// <exception cref="GoogleGroupsException">Google could not say.</exception>
    internal async Task<IReadOnlyDictionary<string, string[]>> FindUnusableAsync(IReadOnlyList<string> addresses, CancellationToken cancellationToken)
    {
        // Together, so ten groups stay well within the time of one request.
        var statuses = await Task.WhenAll(addresses.Select(async address => (Address: address, Status: await groups.GetStatusAsync(address, cancellationToken))));
        return statuses
            .Where(group => group.Status != GoogleGroupStatus.Usable)
            .GroupBy(group => FieldOf(group.Status), group => group.Address)
            .ToDictionary(field => field.Key, field => field.ToArray());
    }

    private static string FieldOf(GoogleGroupStatus status) => status switch
    {
        GoogleGroupStatus.NotFound => "groups-unknown",
        GoogleGroupStatus.NoSecurityLabel => "groups-not-security",
        _ => "groups-unreadable",
    };
}

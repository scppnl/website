using System.Globalization;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api.Bold;

/// <summary>
/// How the API reaches Bold: the organization the locks belong to, the Bold device of every lock and the API key. Required at
/// startup in every environment. A class, not a record, so that a stray log of it cannot print the key.
/// </summary>
internal sealed class BoldSettings(long organizationId, IReadOnlyDictionary<AccessLockId, long> devices, BoldCredentials credentials)
{
    private const string ConfigurationError =
        "Configure Bold:OrganizationId and Bold:Devices:<lock> for every lock as positive whole numbers, and ACCESS_BOLD_API_KEY_JSON (key_id, secret).";

    internal long OrganizationId { get; } = organizationId;

    /// <summary>The Bold device id of each lock.</summary>
    internal IReadOnlyDictionary<AccessLockId, long> Devices { get; } = devices;

    internal BoldCredentials Credentials { get; } = credentials;

    internal static BoldSettings Load(IConfiguration configuration)
    {
        // Never includes the secret JSON or a parsing exception in startup logs.
        var credentials = BoldCredentials.Load(configuration["ACCESS_BOLD_API_KEY_JSON"], ConfigurationError);
        var organizationId = Positive(configuration["Bold:OrganizationId"]);
        var devices = new Dictionary<AccessLockId, long>();
        foreach (var lockId in Enum.GetValues<AccessLockId>()) {
            if (Positive(configuration[$"Bold:Devices:{lockId}"]) is { } device) {
                devices[lockId] = device;
            }
        }

        return organizationId is null || devices.Count != Enum.GetValues<AccessLockId>().Length
            ? throw new InvalidOperationException(ConfigurationError)
            : new(organizationId.Value, devices, credentials);
    }

    private static long? Positive(string? value) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;
}

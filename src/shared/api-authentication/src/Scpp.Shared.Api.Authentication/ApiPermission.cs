namespace Scpp.Shared.Api.Authentication;

/// <summary>A permission the auth API puts in a token, as a host's configuration names it.</summary>
public static class ApiPermission
{
    /// <summary>Reads the permission at <paramref name="key"/>.</summary>
    /// <exception cref="InvalidOperationException">There is no value, or it is not a permission name.</exception>
    public static string Required(IConfiguration configuration, string key) => Read(configuration, key, null);

    /// <summary>Reads the permission at <paramref name="key"/>, or <paramref name="defaultName"/> when the setting is absent.</summary>
    /// <exception cref="InvalidOperationException">There is no value, or it is not a permission name.</exception>
    public static string OrDefault(IConfiguration configuration, string key, string defaultName) => Read(configuration, key, defaultName);

    private static string Read(IConfiguration configuration, string key, string? defaultName)
    {
        var name = configuration[key] ?? defaultName;
        return name is not null && IsName(name)
            ? name
            : throw new InvalidOperationException($"Configure {key} as a lowercase dotted permission name, such as 'bookings.manage'.");
    }

    /// <summary>Dot-separated lowercase segments of ASCII letters, digits and hyphens, such as <c>access-requests.manage</c>.</summary>
    public static bool IsName(string name) =>
        name.Split('.').All(segment => segment.Length > 0 &&
            segment.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-'));
}

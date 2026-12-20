namespace Scpp.Shared.Api.Authentication;

public static class ApiPermission
{
    public static string Required(IConfiguration configuration, string key) => Read(configuration, key, null);

    public static string OrDefault(IConfiguration configuration, string key, string defaultName) => Read(configuration, key, defaultName);

    private static string Read(IConfiguration configuration, string key, string? defaultName)
    {
        var name = configuration[key] ?? defaultName;
        return name is not null && IsName(name)
            ? name
            : throw new InvalidOperationException($"Configure {key} as a lowercase dotted permission name, such as 'bookings.manage'.");
    }

    public static bool IsName(string name) =>
        name.Split('.').All(segment => segment.Length > 0 &&
            segment.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-'));
}

namespace Scpp.Foundation.Auth.Api.Configuration;

/// <summary>Validated sign-in settings. Every redirect target is derived from these values only.</summary>
internal sealed record AuthSettings(
    Uri ApiOrigin,
    Uri FrontendOrigin,
    string PostSignInPath,
    IReadOnlySet<string> AllowedDomains,
    IReadOnlySet<string> AllowedEmails,
    IReadOnlyList<PermissionRule> Permissions,
    string ClientId,
    string ClientSecret)
{
    // The frontend contract (PR #53): these pages exist and cannot be configured away.
    internal const string SignInPath = "/inloggen";
    internal const string AccessDeniedPath = "/inloggen/geen-toegang";
    internal const string CallbackPath = "/auth/google/callback";

    internal const int MaxReturnPathLength = 200;

    private const string ConfigurationError =
        "Configure AUTH_GOOGLE_CLIENT_SECRET, Auth:Google:ClientId, Auth:ApiOrigin, Auth:FrontendOrigin, Auth:PostSignInPath and Auth:AllowedDomains. " +
        "Each Auth:Permissions entry needs a lowercase dotted Name and Groups that are addresses on an allowed domain. " +
        "Origins must be bare HTTPS origins outside Development.";

    internal Uri CallbackUri => new(ApiOrigin, CallbackPath);

    internal Uri FrontendUri(string path) => new(FrontendOrigin, path);

    /// <summary>
    /// The value when it is a page of the frontend, otherwise <c>null</c>. A page is a plain path: it starts with a
    /// single <c>/</c> and holds only ASCII letters, digits and <c>- _ . ~ /</c>, so there is no scheme, host, query,
    /// fragment, escape or backslash, no empty segment and no <c>.</c> or <c>..</c> segment. The sign-in pages are
    /// refused: returning to them would only loop. The path is always resolved against <c>Auth:FrontendOrigin</c>,
    /// which is what keeps a redirect on the site. Nothing else is ever echoed or followed.
    /// </summary>
    internal static string? AllowedReturnPath(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxReturnPathLength || value[0] != '/' ||
            !value.All(IsReturnPathCharacter) || value.Contains("//", StringComparison.Ordinal) ||
            value.Split('/').Any(segment => segment is "." or "..") || IsSignInPage(value)) {
            return null;
        }

        return value;
    }

    private static bool IsReturnPathCharacter(char character) =>
        char.IsAsciiLetterOrDigit(character) || character is '/' or '-' or '_' or '.' or '~';

    private static bool IsSignInPage(string path) =>
        path.Equals(SignInPath, StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(SignInPath + "/", StringComparison.OrdinalIgnoreCase);

    internal static AuthSettings Load(IConfiguration configuration, IHostEnvironment environment)
    {
        var secret = configuration["AUTH_GOOGLE_CLIENT_SECRET"];
        var clientId = configuration["Auth:Google:ClientId"];
        var postSignIn = configuration["Auth:PostSignInPath"] ?? "/";
        var domains = ReadSet(configuration, "Auth:AllowedDomains");
        var emails = ReadSet(configuration, "Auth:AllowedEmails");
        var permissions = ReadPermissions(configuration, domains);
        var apiOrigin = ParseOrigin(configuration["Auth:ApiOrigin"], environment);
        var frontendOrigin = ParseOrigin(configuration["Auth:FrontendOrigin"], environment);

        if (string.IsNullOrWhiteSpace(secret) ||
            string.IsNullOrWhiteSpace(clientId) || !clientId.EndsWith(".apps.googleusercontent.com", StringComparison.Ordinal) ||
            apiOrigin is null || frontendOrigin is null || permissions is null ||
            !IsLocalPath(postSignIn) ||
            domains.Count == 0 || domains.Any(domain => !IsHostname(domain)) ||
            emails.Any(email => !email.All(char.IsAscii) || !email.Contains('@', StringComparison.Ordinal))) {
            throw new InvalidOperationException(ConfigurationError);
        }

        return new(apiOrigin, frontendOrigin, postSignIn, domains, emails, permissions, clientId, secret);
    }

    /// <summary>Null when any entry is invalid. Names are unique, and every group is an address on an allowed domain.</summary>
    private static List<PermissionRule>? ReadPermissions(IConfiguration configuration, IReadOnlySet<string> domains)
    {
        var rules = new List<PermissionRule>();
        
        foreach (var section in configuration.GetSection("Auth:Permissions").GetChildren()) {
            var name = section["Name"] ?? "";
            var groups = ReadSet(section, "Groups");
            if (!IsPermissionName(name) || rules.Exists(rule => rule.Name == name) ||
                groups.Count == 0 || !groups.All(group => IsGroupAddress(group, domains))) {
                return null;
            }

            rules.Add(new(name, groups));
        }

        return rules;
    }

    /// <summary>Dot-separated lowercase segments of ASCII letters, digits and hyphens, such as <c>bookings.manage</c>.</summary>
    private static bool IsPermissionName(string name) =>
        name.Split('.').All(segment => segment.Length > 0 && segment.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-'));

    /// <summary>One local part and an allowed domain, in a deliberately small character set: it ends up in a query string literal.</summary>
    private static bool IsGroupAddress(string address, IReadOnlySet<string> domains)
    {
        var at = address.IndexOf('@', StringComparison.Ordinal);
        
        return at > 0 && at == address.LastIndexOf('@') && at < address.Length - 1 &&
            address.All(character => char.IsAsciiLetterOrDigit(character) || character is '@' or '.' or '_' or '-' or '+') &&
            domains.Contains(address[(at + 1)..]);
    }

    private static HashSet<string> ReadSet(IConfiguration configuration, string section) =>
        configuration.GetSection(section).GetChildren()
            .Select(child => (child.Value ?? "").Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static bool IsLocalPath(string path) =>
        path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal) &&
        !path.Contains('\\', StringComparison.Ordinal) && !path.Any(char.IsControl);

    private static bool IsHostname(string domain) =>
        domain.All(char.IsAscii) && !domain.Contains('*', StringComparison.Ordinal) && domain.Contains('.', StringComparison.Ordinal) &&
        Uri.CheckHostName(domain) == UriHostNameType.Dns;

    private static Uri? ParseOrigin(string? value, IHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value, UriKind.Absolute, out var origin) ||
            origin.GetLeftPart(UriPartial.Authority) != value || origin.UserInfo.Length > 0) {
            return null;
        }

        var loopback = origin.IsLoopback;
        var allowed = origin.Scheme == Uri.UriSchemeHttps && !loopback ||
            environment.IsDevelopment() && loopback && (origin.Scheme == Uri.UriSchemeHttp || origin.Scheme == Uri.UriSchemeHttps);
        return allowed ? origin : null;
    }
}

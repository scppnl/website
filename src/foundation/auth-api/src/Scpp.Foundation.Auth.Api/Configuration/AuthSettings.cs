using System.Collections.Frozen;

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

    /// <summary>
    /// The pages of the foundation site that may be the landing page after sign-in: every page a visitor can
    /// reach, except the sign-in pages (returning to them would only loop) and the 404 page. Matched exactly and
    /// case-sensitively. A new page is added here together with the frontend's <c>RETURN_PATHS</c>; CI checks that
    /// the two lists and the frontend's routes agree.
    /// </summary>
    internal static readonly FrozenSet<string> ReturnPages = new[]
    {
        "/",
        "/gebouw",
        "/ligging",
        "/tarieven",
        "/reserveren",
        "/contact",
        "/toegang-aanvragen",
        "/beheer",
        "/beheer/toegangsaanvragen",
        "/beheer/reserveringen",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// A single access request of the manager page is also a valid landing page: this prefix, directly followed by the 20 letters and digits
    /// of an access request id. A frontend test and <c>eng/return-pages.test.mjs</c> check that the frontend uses the same prefix.
    /// </summary>
    internal const string AccessRequestReturnPrefix = "/beheer/toegangsaanvragen/";

    private const int AccessRequestIdLength = 20;

    /// <summary>
    /// A single reservation of the manager page is also a valid landing page: this prefix, directly followed by the id of a reservation, a
    /// lowercase UUID (<c>8-4-4-4-12</c> hexadecimal digits, the form the booking API accepts). A frontend test and
    /// <c>eng/return-pages.test.mjs</c> check that the frontend uses the same prefix and id shape.
    /// </summary>
    internal const string ReservationReturnPrefix = "/beheer/reserveringen/";

    private const int ReservationIdLength = 36;

    private const string ConfigurationError =
        "Configure AUTH_GOOGLE_CLIENT_SECRET, Auth:Google:ClientId, Auth:ApiOrigin, Auth:FrontendOrigin, Auth:PostSignInPath and Auth:AllowedDomains. " +
        "Each Auth:Permissions entry needs a lowercase dotted Name and Groups that are addresses on an allowed domain. " +
        "Origins must be bare HTTPS origins outside Development.";

    internal Uri CallbackUri => new(ApiOrigin, CallbackPath);

    internal Uri FrontendUri(string path) => new(FrontendOrigin, path);

    /// <summary>
    /// The value when it is one of <see cref="ReturnPages"/>, one access request page (<see cref="AccessRequestReturnPrefix"/> and an id) or one
    /// reservation page (<see cref="ReservationReturnPrefix"/> and an id), otherwise <c>null</c>. Nothing else is ever echoed or followed: an id is
    /// matched character by character, so no query, fragment, slash, dot or escape sequence can pass.
    /// </summary>
    internal static string? AllowedReturnPath(string? value) =>
        value is not null && (ReturnPages.Contains(value) || IsAccessRequestPage(value) || IsReservationPage(value)) ? value : null;

    private static bool IsAccessRequestPage(string value) =>
        value.Length == AccessRequestReturnPrefix.Length + AccessRequestIdLength &&
        value.StartsWith(AccessRequestReturnPrefix, StringComparison.Ordinal) &&
        value.AsSpan(AccessRequestReturnPrefix.Length).IndexOfAnyExcept(IdCharacters) < 0;

    private static bool IsReservationPage(string value)
    {
        if (value.Length != ReservationReturnPrefix.Length + ReservationIdLength ||
            !value.StartsWith(ReservationReturnPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var id = value.AsSpan(ReservationReturnPrefix.Length);
        for (var index = 0; index < id.Length; index++)
        {
            var isHyphen = index is 8 or 13 or 18 or 23;
            if (isHyphen ? id[index] != '-' : !LowercaseHexCharacters.Contains(id[index]))
            {
                return false;
            }
        }

        return true;
    }

    private static readonly System.Buffers.SearchValues<char> IdCharacters =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789");

    private static readonly System.Buffers.SearchValues<char> LowercaseHexCharacters =
        System.Buffers.SearchValues.Create("0123456789abcdef");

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

    internal static Uri? ParseOrigin(string? value, IHostEnvironment environment)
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

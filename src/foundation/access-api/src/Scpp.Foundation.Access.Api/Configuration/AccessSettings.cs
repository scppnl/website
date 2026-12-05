namespace Scpp.Foundation.Access.Api.Configuration;

/// <summary>
/// Validated settings of the access API: which tokens it accepts and which permission lets a user manage requests.
/// </summary>
/// <param name="Issuer">The auth API's origin (<c>iss</c>), which also serves the signing keys.</param>
/// <param name="Audience">The origin the tokens are meant for (<c>aud</c>): the gateway's public origin.</param>
/// <param name="ManagePermission">The permission, granted through a Workspace group, that lets a user manage requests.</param>
internal sealed record AccessSettings(Uri Issuer, Uri Audience, string ManagePermission)
{
    internal const string DefaultManagePermission = "access-requests.manage";

    private const string ConfigurationError =
        "Configure Access:Auth:Issuer and Access:Auth:Audience as bare HTTPS origins (loopback over HTTP is allowed in Development only) " +
        "and Access:ManagePermission as a lowercase dotted permission name.";

    internal string IssuerValue => Issuer.GetLeftPart(UriPartial.Authority);

    internal string AudienceValue => Audience.GetLeftPart(UriPartial.Authority);

    internal Uri JwksUri => new(Issuer, "/auth/jwks");

    internal static AccessSettings Load(IConfiguration configuration, IHostEnvironment environment)
    {
        var issuer = ParseOrigin(configuration["Access:Auth:Issuer"], environment);
        var audience = ParseOrigin(configuration["Access:Auth:Audience"], environment);
        var permission = configuration["Access:ManagePermission"] ?? DefaultManagePermission;
        return issuer is null || audience is null || !IsPermissionName(permission)
            ? throw new InvalidOperationException(ConfigurationError)
            : new(issuer, audience, permission);
    }

    /// <summary>Dot-separated lowercase segments of ASCII letters, digits and hyphens, such as <c>access-requests.manage</c>.</summary>
    private static bool IsPermissionName(string name) =>
        name.Split('.').All(segment => segment.Length > 0 &&
            segment.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-'));

    private static Uri? ParseOrigin(string? value, IHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(value) || !Uri.TryCreate(value, UriKind.Absolute, out var origin) ||
            origin.GetLeftPart(UriPartial.Authority) != value || origin.UserInfo.Length > 0) {
            return null;
        }

        var allowed = origin.Scheme == Uri.UriSchemeHttps && !origin.IsLoopback ||
            environment.IsDevelopment() && origin.IsLoopback && (origin.Scheme == Uri.UriSchemeHttp || origin.Scheme == Uri.UriSchemeHttps);
        return allowed ? origin : null;
    }
}

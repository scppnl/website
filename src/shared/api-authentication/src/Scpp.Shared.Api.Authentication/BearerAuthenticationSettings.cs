namespace Scpp.Shared.Api.Authentication;

/// <summary>Which tokens a host accepts: who issued them and who they are meant for.</summary>
/// <param name="Issuer">The auth API's origin (<c>iss</c>), which also serves the signing keys.</param>
/// <param name="Audience">The origin the tokens are meant for (<c>aud</c>): the gateway's public origin.</param>
public sealed record BearerAuthenticationSettings(Uri Issuer, Uri Audience)
{
    /// <summary>The value of <c>iss</c> a token must carry.</summary>
    public string IssuerValue => Issuer.GetLeftPart(UriPartial.Authority);

    /// <summary>The value of <c>aud</c> a token must carry.</summary>
    public string AudienceValue => Audience.GetLeftPart(UriPartial.Authority);

    /// <summary>Where the auth API publishes its signing keys.</summary>
    public Uri JwksUri => new(Issuer, "/auth/jwks");

    /// <summary>
    /// Reads <c>{section}:Issuer</c> and <c>{section}:Audience</c>, which must be bare HTTPS origins. A loopback origin over HTTP or
    /// HTTPS is allowed in Development only.
    /// </summary>
    /// <exception cref="InvalidOperationException">A setting is missing or is not an allowed origin.</exception>
    public static BearerAuthenticationSettings Load(IConfiguration configuration, IHostEnvironment environment, string section)
    {
        var issuer = ParseOrigin(configuration[$"{section}:Issuer"], environment);
        var audience = ParseOrigin(configuration[$"{section}:Audience"], environment);
        return issuer is null || audience is null
            ? throw new InvalidOperationException(
                $"Configure {section}:Issuer and {section}:Audience as bare HTTPS origins (loopback over HTTP is allowed in Development only).")
            : new(issuer, audience);
    }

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

namespace Scpp.Shared.Api.Authentication;

public sealed record BearerAuthenticationSettings(Uri Issuer, Uri Audience)
{
    public string IssuerValue => Issuer.GetLeftPart(UriPartial.Authority);

    public string AudienceValue => Audience.GetLeftPart(UriPartial.Authority);

    public Uri JwksUri => new(Issuer, "/auth/jwks");

    /// <summary>A loopback origin over HTTP or HTTPS is allowed in Development only.</summary>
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

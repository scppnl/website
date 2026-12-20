namespace Scpp.Foundation.Auth.Api.Configuration;

internal sealed record TokenSettings(Uri Audience)
{
    private const string ConfigurationError =
        "Configure Auth:Tokens:Audience as a bare HTTPS origin (loopback over HTTP is allowed in Development only).";

    internal string AudienceValue => Audience.GetLeftPart(UriPartial.Authority);

    internal static TokenSettings Load(IConfiguration configuration, IHostEnvironment environment) =>
        AuthSettings.ParseOrigin(configuration["Auth:Tokens:Audience"], environment) is { } audience
            ? new(audience)
            : throw new InvalidOperationException(ConfigurationError);
}

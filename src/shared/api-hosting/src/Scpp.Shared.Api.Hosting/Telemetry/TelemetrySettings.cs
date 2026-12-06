using System.Globalization;
using System.Text.RegularExpressions;

namespace Scpp.Shared.Api.Hosting.Telemetry;

/// <summary>
/// Where traces go. Export is off unless <c>Telemetry:Enabled</c> is true, so a local run and the tests send nothing anywhere.
/// </summary>
/// <param name="ProjectId">The Google Cloud project the traces belong to (the <c>gcp.project_id</c> resource attribute); null when export is off.</param>
/// <param name="Endpoint">The OTLP/HTTP traces endpoint, including <c>/v1/traces</c>.</param>
/// <param name="SamplingRatio">The share of traces that is recorded and exported, from 0 to 1.</param>
public sealed partial record TelemetrySettings(string? ProjectId, Uri Endpoint, double SamplingRatio)
{
    public const string DefaultEndpoint = "https://telemetry.googleapis.com/v1/traces";

    private const string ConfigurationError =
        "Configure Telemetry:Enabled as true or false. When enabled, Telemetry:ProjectId must be a Google Cloud project id, and " +
        "Telemetry:Endpoint (default " + DefaultEndpoint + ", the only one that gets a Google token) an https URL, or an http URL on this machine. " +
        "Telemetry:SamplingRatio must be a number from 0 to 1.";

    private static readonly Uri GoogleEndpoint = new(DefaultEndpoint);

    /// <summary>Export is on exactly when there is a project to send the traces to.</summary>
    public bool ExportEnabled => ProjectId is not null;

    /// <summary>
    /// Requests carry the service account's token only when they go to Google's own endpoint. Any other collector, on this machine or
    /// on the internet, gets the spans without a Google credential.
    /// </summary>
    public bool AuthenticateWithGoogle => Endpoint == GoogleEndpoint;

    public static TelemetrySettings Load(IConfiguration configuration)
    {
        var enabled = ParseEnabled(configuration["Telemetry:Enabled"]);
        var endpoint = ParseEndpoint(configuration["Telemetry:Endpoint"]);
        var ratio = ParseRatio(configuration["Telemetry:SamplingRatio"]);
        if (!enabled) {
            return new(null, endpoint, ratio);
        }

        var projectId = configuration["Telemetry:ProjectId"];
        if (string.IsNullOrEmpty(projectId) || !ProjectIdPattern().IsMatch(projectId)) {
            throw new InvalidOperationException(ConfigurationError);
        }

        return new(projectId, endpoint, ratio);
    }

    private static bool ParseEnabled(string? value)
    {
        if (string.IsNullOrEmpty(value)) {
            return false;
        }

        return bool.TryParse(value, out var enabled) ? enabled : throw new InvalidOperationException(ConfigurationError);
    }

    private static Uri ParseEndpoint(string? value)
    {
        if (!Uri.TryCreate(string.IsNullOrEmpty(value) ? DefaultEndpoint : value, UriKind.Absolute, out var endpoint)
            || endpoint.Scheme != Uri.UriSchemeHttps && !(endpoint.Scheme == Uri.UriSchemeHttp && endpoint.IsLoopback)) {
            throw new InvalidOperationException(ConfigurationError);
        }

        return endpoint;
    }

    private static double ParseRatio(string? value)
    {
        if (string.IsNullOrEmpty(value)) {
            return 1;
        }

        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ratio) || ratio is < 0 or > 1) {
            throw new InvalidOperationException(ConfigurationError);
        }

        return ratio;
    }

    [GeneratedRegex("^[a-z][a-z0-9-]{4,28}[a-z0-9]$")]
    private static partial Regex ProjectIdPattern();
}

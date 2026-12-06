using System.Reflection;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Scpp.Shared.Api.Hosting.Google;

namespace Scpp.Shared.Api.Hosting.Telemetry;

public static class TelemetrySetup
{
    private const string CloudPlatformScope = "https://www.googleapis.com/auth/cloud-platform";

    /// <summary>
    /// Records a span for every request and every outgoing HTTP call and, when <c>Telemetry:Enabled</c> is true, sends them to Cloud
    /// Trace over OTLP. Call it after the host's configuration is complete. Tracing itself is always on, because the trace id of a
    /// response and of the log events comes from the request's activity.
    /// </summary>
    /// <param name="builder">The host builder.</param>
    /// <param name="serviceName">The name the traces show, such as <c>contact-api</c>.</param>
    /// <param name="apiAssembly">The assembly of the API; its version is the service version.</param>
    public static WebApplicationBuilder AddApiTelemetry(this WebApplicationBuilder builder, string serviceName, Assembly apiAssembly) =>
        builder.AddApiTelemetry(serviceName, apiAssembly, null);

    internal static WebApplicationBuilder AddApiTelemetry(
        this WebApplicationBuilder builder, string serviceName, Assembly apiAssembly, TelemetryAuthentication? authentication)
    {
        var settings = TelemetrySettings.Load(builder.Configuration);
        builder.Services.AddSingleton(settings);
        builder.Services.AddHostedService<TelemetryFlushService>();
        // Cloud Run stops a container ten seconds after SIGTERM; leave time to flush the spans before that.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(8));

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName, serviceVersion: apiAssembly.GetName().Version?.ToString(3))
                .AddAttributes(ResourceAttributes(settings, builder.Environment)))
            .WithTracing(tracing =>
            {
                // Not parent-based: a client that sends "not sampled" cannot switch tracing off for this API.
                tracing.SetSampler(settings.SamplingRatio >= 1 ? new AlwaysOnSampler() : new TraceIdRatioBasedSampler(settings.SamplingRatio));
                tracing.AddAspNetCoreInstrumentation();
                tracing.AddHttpClientInstrumentation(options =>
                    options.FilterHttpRequestMessage = request => ShouldTrace(request, settings));
                if (settings.ExportEnabled) {
                    tracing.AddOtlpExporter(options => ConfigureExporter(options, settings, authentication));
                }
            });
        return builder;
    }

    /// <summary>The calls that send or authorize the traces themselves are not traced, or every export would produce a span.</summary>
    internal static bool ShouldTrace(HttpRequestMessage request, TelemetrySettings settings) =>
        request.RequestUri is not { } uri
        || !uri.Authority.Equals(settings.Endpoint.Authority, StringComparison.OrdinalIgnoreCase)
           && !uri.Host.Equals(GoogleMetadata.Host, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<KeyValuePair<string, object>> ResourceAttributes(TelemetrySettings settings, IHostEnvironment environment)
    {
        yield return new("deployment.environment.name", environment.EnvironmentName);
        if (settings.ProjectId is not null) {
            yield return new("gcp.project_id", settings.ProjectId);
        }

        if (Environment.GetEnvironmentVariable("K_SERVICE") is { Length: > 0 } service) {
            yield return new("cloud.provider", "gcp");
            yield return new("cloud.platform", "gcp_cloud_run");
            yield return new("faas.name", service);
            if (Environment.GetEnvironmentVariable("K_REVISION") is { Length: > 0 } revision) {
                yield return new("faas.version", revision);
            }
        }
    }

    private static void ConfigureExporter(OtlpExporterOptions options, TelemetrySettings settings, TelemetryAuthentication? authentication)
    {
        // Set in code, the endpoint is used as it is, so it already ends in /v1/traces.
        options.Endpoint = settings.Endpoint;
        options.Protocol = OtlpExportProtocol.HttpProtobuf;
        options.TimeoutMilliseconds = 5000;
        options.ExportProcessorType = ExportProcessorType.Batch;
        options.BatchExportProcessorOptions = new BatchExportActivityProcessorOptions
        {
            ScheduledDelayMilliseconds = 2000,
            ExporterTimeoutMilliseconds = 5000,
        };
        options.HttpClientFactory = () => CreateExporterClient(settings, authentication);
    }

    private static HttpClient CreateExporterClient(TelemetrySettings settings, TelemetryAuthentication? authentication)
    {
        HttpMessageHandler handler = new SocketsHttpHandler { AllowAutoRedirect = false };
        if (authentication is not null || settings.AuthenticateWithGoogle) {
            var metadata = new HttpClient(authentication?.MetadataHandler ?? new SocketsHttpHandler { AllowAutoRedirect = false })
            {
                Timeout = TimeSpan.FromSeconds(5),
            };
            handler = new GoogleBearerTokenHandler(new MetadataAccessTokenSource(metadata, CloudPlatformScope, TimeProvider.System))
            {
                InnerHandler = handler,
            };
        }

        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
    }
}

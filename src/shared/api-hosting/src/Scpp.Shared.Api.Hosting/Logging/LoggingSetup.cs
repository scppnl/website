using Serilog;
using Serilog.Events;

namespace Scpp.Shared.Api.Hosting.Logging;

/// <summary>
/// Serilog behind Microsoft.Extensions.Logging for every API: application code uses <c>ILogger&lt;T&gt;</c> and structured message
/// templates. Every event carries the trace and span id of the request, so a log line can be found from a trace and the other way round.
/// </summary>
public static class LoggingSetup
{
    public static void AddApiLogging(this WebApplicationBuilder builder)
    {
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog((services, configuration) => configuration
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", builder.Environment.ApplicationName)
            .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName)
            .ReadFrom.Services(services)
            .WriteTo.Console(outputTemplate:
                "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {TraceId} {SpanId} {SourceContext} {Message:lj} {Properties:j}{NewLine}{Exception}"),
            preserveStaticLogger: true);
    }

    /// <summary>One event per request with its method, path, status and duration, from the host's own logger.</summary>
    public static void UseApiRequestLogging(this WebApplication app) =>
        app.UseSerilogRequestLogging(options =>
            options.Logger = app.Services.GetRequiredService<Serilog.ILogger>());
}

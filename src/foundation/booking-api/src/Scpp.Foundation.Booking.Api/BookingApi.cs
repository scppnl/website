using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Hosting.Hosting;
using Scpp.Shared.Api.Hosting.Logging;
using Scpp.Shared.Api.Hosting.Telemetry;
using Scpp.Shared.Api.Hosting.Tracing;
using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Api.Endpoints;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Api.Verification;

namespace Scpp.Foundation.Booking.Api;

internal static class BookingApi
{
    internal static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.AddApiLogging();
        AddServices(builder);
        configure?.Invoke(builder);
        builder.Services.AddSingleton(TurnstileSettings.Load(builder.Configuration, builder.Environment));
        builder.Services.AddSingleton(BookingEmailSettings.Load(builder.Configuration));
        builder.AddApiTelemetry("booking-api", typeof(BookingApi).Assembly);

        AddCors(builder);

        var app = builder.Build();
        app.UseApiRequestLogging();
        app.UseApiHosting();
        app.UseCors();
        app.MapGet("/", DummyEndpoint.Get);
        app.MapPost("/bookings", (BookingRequestDto request, BookingEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PostAsync(request, cancellationToken));
        return app;
    }

    private static void AddServices(WebApplicationBuilder builder)
    {
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, BookingJsonContext.Default));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<BookingRequestValidator>();
        builder.Services.AddHttpClient<TurnstileVerifier>(client => client.Timeout = TimeSpan.FromSeconds(10));
        builder.Services.AddSingleton<GmailTokenProvider>();
        builder.Services.AddHttpClient("gmail-oauth", client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddHttpClient<IBookingEmailSender, GmailBookingEmailSender>(client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddScoped<BookingEndpoint>();
    }

    private static void AddCors(WebApplicationBuilder builder)
    {
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins")
            .GetChildren().Select(origin => origin.Value).OfType<string>().ToArray();
        if (allowedOrigins.Contains("*")) {
            throw new InvalidOperationException("Cors:AllowedOrigins must contain explicit origins, not '*'.");
        }

        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.WithOrigins(allowedOrigins).WithMethods("POST").WithHeaders("Content-Type").WithExposedHeaders(ApiHeaders.TraceId)));
    }
}

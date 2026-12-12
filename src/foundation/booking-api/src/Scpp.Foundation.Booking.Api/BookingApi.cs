using Scpp.Foundation.Booking.Contracts;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Api.Hosting.Hosting;
using Scpp.Shared.Api.Hosting.Logging;
using Scpp.Shared.Api.Hosting.Telemetry;
using Scpp.Shared.Api.Hosting.Tracing;
using Scpp.Foundation.Booking.Api.Authentication;
using Scpp.Foundation.Booking.Api.Configuration;
using Scpp.Foundation.Booking.Api.Endpoints;
using Scpp.Foundation.Booking.Api.Email;
using Scpp.Foundation.Booking.Api.Serialization;
using Scpp.Foundation.Booking.Api.Storage;
using Scpp.Foundation.Booking.Api.Validation;
using Scpp.Foundation.Booking.Api.Verification;
using Scpp.Shared.Firestore;
using Scpp.Shared.Gmail;

namespace Scpp.Foundation.Booking.Api;

internal static class BookingApi
{
    internal static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.AddApiLogging();
        AddServices(builder);
        configure?.Invoke(builder);
        AddConfiguredServices(builder);
        builder.AddApiTelemetry("booking-api", typeof(BookingApi).Assembly);

        AddCors(builder);

        var app = builder.Build();
        app.UseApiRequestLogging();
        app.UseApiHosting();
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
        MapEndpoints(app);
        return app;
    }

    private static void MapEndpoints(WebApplication app)
    {
        // Every route needs a signed-in user unless it says otherwise: the fallback policy of the authentication library.
        app.MapGet("/", DummyEndpoint.Get).AllowAnonymous();
        app.MapGet("/bookings/availability", (string? from, string? to, HttpContext context, AvailabilityEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.GetAsync(from, to, context, cancellationToken)).AllowAnonymous();
        app.MapPost("/bookings", (BookingRequestDto request, BookingEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PostAsync(request, cancellationToken)).AllowAnonymous();
    }

    /// <summary>Registers what reads the settings, after the configuration is complete: the host does not start without them.</summary>
    private static void AddConfiguredServices(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(TurnstileSettings.Load(builder.Configuration, builder.Environment));
        builder.Services.AddSingleton(BookingEmailSettings.Load(builder.Configuration));
        builder.AddBearerAuthentication(BookingPolicies.AuthSection);
        builder.AddPermissionPolicy(BookingPolicies.Manage, BookingPolicies.PermissionSetting, BookingPolicies.DefaultPermission);
    }

    private static void AddServices(WebApplicationBuilder builder)
    {
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, BookingJsonContext.Default));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<BookingRequestValidator>();
        builder.Services.AddHttpClient<TurnstileVerifier>(client => client.Timeout = TimeSpan.FromSeconds(10));
        builder.Services.AddGmail(provider => provider.GetRequiredService<BookingEmailSettings>().Credentials);
        // Transient: the sender holds a typed HTTP client, which must be renewed with its handler.
        builder.Services.AddTransient<IBookingEmailSender, GmailBookingEmailSender>();
        builder.Services.AddFirestore("Booking:Firestore");
        builder.Services.AddSingleton<IBookingStore, FirestoreBookingStore>();
        builder.Services.AddSingleton<ISlotReader, FirestoreSlotReader>();
        builder.Services.AddScoped<BookingEndpoint>();
        builder.Services.AddScoped<AvailabilityEndpoint>();
    }

    private static void AddCors(WebApplicationBuilder builder)
    {
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins")
            .GetChildren().Select(origin => origin.Value).OfType<string>().ToArray();
        if (allowedOrigins.Contains("*")) {
            throw new InvalidOperationException("Cors:AllowedOrigins must contain explicit origins, not '*'.");
        }

        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.WithOrigins(allowedOrigins).WithMethods("GET", "POST", "PUT").WithHeaders("Authorization", "Content-Type", "If-Match")
                .WithExposedHeaders(ApiHeaders.TraceId)));
    }
}

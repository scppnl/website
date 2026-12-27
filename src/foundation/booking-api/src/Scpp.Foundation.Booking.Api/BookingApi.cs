using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scpp.Foundation.Booking.Api.AccessConflicts;
using Scpp.Foundation.Booking.Api.Management;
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
using Scpp.Foundation.Booking.Api.WebKeys;
using Scpp.Foundation.Booking.Api.WebKeys.Bold;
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
        UsePipeline(app);
        MapEndpoints(app);
        return app;
    }

    private static void UsePipeline(WebApplication app)
    {
        UseRequestStart(app);
        app.UseApiRequestLogging();
        app.UseApiHosting();
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
    }

    /// <summary>First, so that the budget of the WebKey work counts from the start of the request.</summary>
    private static void UseRequestStart(WebApplication app) =>
        app.Use((context, next) =>
        {
            context.RequestServices.GetRequiredService<RequestStart>().Begin();
            return next(context);
        });

    private static void MapEndpoints(WebApplication app)
    {
        // Every route needs a signed-in user unless it says otherwise: the fallback policy of the authentication library.
        app.MapGet("/", DummyEndpoint.Get).AllowAnonymous();
        app.MapGet("/bookings/availability", (string? from, string? to, HttpContext context, AvailabilityEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.GetAsync(from, to, context, cancellationToken)).AllowAnonymous();
        app.MapPost("/bookings", (BookingRequestDto request, HttpContext context, BookingPostEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PostAsync(request, context, cancellationToken)).AllowAnonymous();
        MapManagement(app);
    }

    /// <summary>A route group so none of them can be added without the permission.</summary>
    private static void MapManagement(WebApplication app)
    {
        var managed = app.MapGroup("/bookings").RequireAuthorization(BookingPolicies.Manage);
        managed.MapGet("/", (string? status, BookingReadEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.ListAsync(status, cancellationToken));
        managed.MapGet("/{id}", (string id, HttpContext context, BookingReadEndpoint endpoint, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "private, no-store";
            return endpoint.GetAsync(id, cancellationToken);
        });
        managed.MapPut("/{id}/web-key", (string id, [FromHeader(Name = "If-Match")] string? ifMatch, BookingWebKeyEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PutAsync(id, ifMatch, WebKeyAction.Synchronize, cancellationToken));
        managed.MapPut("/{id}/web-key/email", (string id, [FromHeader(Name = "If-Match")] string? ifMatch, BookingWebKeyEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PutAsync(id, ifMatch, WebKeyAction.Email, cancellationToken));
        managed.MapPut("/{id}", (string id, BookingEditDto edit, [FromHeader(Name = "If-Match")] string? ifMatch, ClaimsPrincipal user, BookingEditEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PutAsync(id, edit, ifMatch, user, cancellationToken));
        managed.MapPut("/{id}/status", (string id, BookingStatusUpdateDto update, [FromHeader(Name = "If-Match")] string? ifMatch, ClaimsPrincipal user, BookingStatusEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PutAsync(id, update, ifMatch, user, cancellationToken));
    }

    /// <summary>The host does not start without them.</summary>
    private static void AddConfiguredServices(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(TurnstileSettings.Load(builder.Configuration, builder.Environment));
        builder.Services.AddSingleton(BookingEmailSettings.Load(builder.Configuration));
        builder.AddBearerAuthentication(BookingPolicies.AuthSection);
        builder.AddPermissionPolicy(BookingPolicies.Manage, BookingPolicies.PermissionSetting, BookingPolicies.DefaultPermission);
        AddBoldWebKeys(builder);
    }

    /// <summary>A provider registered before (by a test) is kept.</summary>
    private static void AddBoldWebKeys(WebApplicationBuilder builder)
    {
        if (!bool.TryParse(builder.Configuration["Booking:WebKeys:Enabled"], out var enabled) || !enabled) {
            return;
        }

        if (CloudKmsWebKeyProtection.ValidKey(builder.Configuration["Booking:WebKeys:KmsKey"]) is null) {
            throw new InvalidOperationException(
                "Configure Booking:WebKeys:KmsKey as a Cloud KMS CryptoKey: projects/{project}/locations/{location}/keyRings/{ring}/cryptoKeys/{key}.");
        }

        builder.Services.AddSingleton(BoldWebKeySettings.Load(builder.Configuration));
        builder.Services.AddSingleton<BoldClient>();
        builder.Services.TryAddSingleton<IBookingWebKeyProvider, BoldWebKeyProvider>();
    }

    private static void AddServices(WebApplicationBuilder builder)
    {
        builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = BookingLimits.RequestBodyBytes);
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
        AddManagementServices(builder);
        AddWebKeyServices(builder.Services);
    }

    private static void AddManagementServices(WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<BookingPostEndpoint>();
        builder.Services.AddSingleton<IAccessPeriodReader, FirestoreAccessPeriodReader>();
        builder.Services.AddSingleton<AccessConflictFinder>();
        builder.Services.AddScoped<BookingDtoFactory>();
        builder.Services.AddSingleton<SlotPlanner>();
        builder.Services.AddSingleton<BookingChanger>();
        builder.Services.AddSingleton<BookingLoader>();
        builder.Services.AddScoped<ManagerBookingEndpoint>();
        builder.Services.AddScoped<BookingReadEndpoint>();
        builder.Services.AddScoped<BookingStatusEndpoint>();
        builder.Services.AddScoped<StatusMailer>();
        builder.Services.AddScoped<BookingEditEndpoint>();
        builder.Services.AddTransient<IRenterEmailSender, GmailRenterEmailSender>();
    }

    private static void AddWebKeyServices(IServiceCollection services)
    {
        services.AddScoped<WebKeyWorkflow>();
        services.AddScoped<WebKeyAvailability>();
        services.AddSingleton<WebKeySuffixes>();
        services.AddScoped<BookingWebKeyEndpoint>();
        services.AddSingleton(WebKeyBudgets.Default);
        services.AddScoped<RequestStart>();
        services.AddScoped<WebKeyDeadlines>();
        services.AddSingleton<IWebKeyProtection, CloudKmsWebKeyProtection>();
        services.AddHttpClient(CloudKmsWebKeyProtection.MetadataClient, client => client.Timeout = TimeSpan.FromSeconds(5))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient(CloudKmsWebKeyProtection.RestClient, client => client.Timeout = TimeSpan.FromSeconds(10))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        // Registered whether or not WebKeys are enabled, so tests can replace Bold; only the Bold provider uses it.
        services.AddHttpClient(BoldWebKeyEndpoints.Client, client => {
                client.BaseAddress = BoldWebKeyEndpoints.BaseAddress;
                client.Timeout = TimeSpan.FromSeconds(10);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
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

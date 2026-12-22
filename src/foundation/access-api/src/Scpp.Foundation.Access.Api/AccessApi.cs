using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Bold;
using Scpp.Foundation.Access.Api.Decisions;
using Scpp.Foundation.Access.Api.Email;
using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.Endpoints;
using Scpp.Foundation.Access.Api.Policies;
using Scpp.Foundation.Access.Api.Reservations;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Api.Storage;
using Scpp.Foundation.Access.Api.Validation;
using Scpp.Foundation.Access.Contracts;
using Scpp.Shared.Api.Authentication;
using Scpp.Shared.Api.Hosting.Hosting;
using Scpp.Shared.Api.Hosting.Logging;
using Scpp.Shared.Api.Hosting.Telemetry;
using Scpp.Shared.Api.Hosting.Tracing;
using Scpp.Shared.Firestore;
using Scpp.Shared.Gmail;
using Scpp.Shared.GoogleGroups;

namespace Scpp.Foundation.Access.Api;

internal static class AccessApi
{
    internal static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.AddApiLogging();
        AddJson(builder);
        AddStorage(builder);
        configure?.Invoke(builder);
        AddAuthentication(builder);
        builder.AddApiTelemetry("access-api", typeof(AccessApi).Assembly);
        AddSettings(builder);
        AddCors(builder);

        var app = builder.Build();
        UsePipeline(app);
        MapEndpoints(app);
        return app;
    }

    private static void UsePipeline(WebApplication app)
    {
        app.UseApiRequestLogging();
        app.UseApiHosting();
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
    }

    private static void AddJson(WebApplicationBuilder builder) =>
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, AccessJsonContext.Default));

    /// <summary>After the configuration is complete: the host does not start without the settings.</summary>
    private static void AddAuthentication(WebApplicationBuilder builder)
    {
        builder.AddBearerAuthentication(AccessPolicies.AuthSection);
        builder.AddPermissionPolicy(AccessPolicies.Manage, AccessPolicies.PermissionSetting, AccessPolicies.DefaultPermission);
    }

    private static void MapEndpoints(WebApplication app)
    {
        app.MapGet("/", DummyEndpoint.Get).AllowAnonymous();

        // Resources, not operations: the HTTP method says what happens.
        var requests = app.MapGroup("/access/requests");
        requests.MapPost("/", (SubmitAccessRequestDto request, ClaimsPrincipal user, AccessRequestsEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PostAsync(request, user, cancellationToken));

        // Anyone signed in may see when the clubhouse is rented, to pick a period that is free.
        app.MapGet("/access/blocked-periods", (string? from, string? to, BlockedPeriodsEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.GetAsync(from, to, cancellationToken));

        var managed = requests.MapGroup("").RequireAuthorization(AccessPolicies.Manage);
        managed.MapGet("/", (string? status, AccessRequestReadEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.ListAsync(status, cancellationToken));
        managed.MapGet("/{id}", (string id, AccessRequestReadEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.GetAsync(id, cancellationToken));
        managed.MapPut("/{id}/decision", (string id, AccessRequestDecisionDto decision, [FromHeader(Name = "If-Match")] string? ifMatch, ClaimsPrincipal user, AccessRequestDecisionEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PutAsync(id, decision, ifMatch, user, cancellationToken));
        managed.MapPut("/{id}/lock-access", (string id, [FromHeader(Name = "If-Match")] string? ifMatch, ClaimsPrincipal user, AccessRequestLockAccessEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PutAsync(id, ifMatch, user, cancellationToken));
        managed.MapDelete("/{id}/decision", (string id, [FromHeader(Name = "If-Match")] string? ifMatch, ClaimsPrincipal user, AccessRequestDecisionEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.DeleteAsync(id, ifMatch, user, cancellationToken));

        MapPolicies(app);
    }

    private static void MapPolicies(WebApplication app)
    {
        var policies = app.MapGroup("/access/policies").RequireAuthorization(AccessPolicies.Manage);
        policies.MapGet("/", (AccessPoliciesEndpoint endpoint, CancellationToken cancellationToken) => endpoint.GetAsync(cancellationToken));
        policies.MapPut("/{category}", (string category, AccessPolicyRulesDto rules, [FromHeader(Name = "If-Match")] string? ifMatch, ClaimsPrincipal user, AccessPoliciesEndpoint endpoint, CancellationToken cancellationToken) =>
            endpoint.PutAsync(category, rules, ifMatch, user, cancellationToken));
    }

    private static void AddSettings(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(AccessEmailSettings.Load(builder.Configuration, builder.Environment));
        builder.Services.AddSingleton(BoldSettings.Load(builder.Configuration));
    }

    /// <summary>The settings are read from the container when first needed, like the authentication's, so a test can still change the configuration and replace the HTTP transport after this has run.</summary>
    private static void AddStorage(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddFirestore("Access:Firestore");
        builder.Services.AddSingleton<IAccessRequestStore, FirestoreAccessRequestStore>();
        builder.Services.AddSingleton<AccessRequestValidator>();
        builder.Services.AddGmail(provider => provider.GetRequiredService<AccessEmailSettings>().Credentials);
        // Transient: the sender holds a typed HTTP client, which must be renewed with its handler.
        builder.Services.AddTransient<IAccessRequestEmailSender, GmailAccessRequestEmailSender>();
        AddBold(builder);
        builder.Services.AddScoped<AccessDecisionNotifier>();
        AddReservations(builder);
        AddPolicies(builder);
        AddSubmission(builder);
        builder.Services.AddScoped<AccessRequestReadEndpoint>();
        builder.Services.AddScoped<AccessRequestDecisionEndpoint>();
        builder.Services.AddScoped<AccessRequestLockAccessEndpoint>();
    }

    private static void AddSubmission(WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<AccessRequestSubmitter>();
        builder.Services.AddScoped<SubmissionFollowUp>();
        builder.Services.AddScoped<AccessRequestsEndpoint>();
    }

    private static void AddReservations(WebApplicationBuilder builder)
    {
        builder.Services.AddSingleton<IBookedSlotReader, FirestoreBookedSlotReader>();
        builder.Services.AddScoped<BlockedPeriodReader>();
        builder.Services.AddScoped<AccessRequestDtoFactory>();
        builder.Services.AddScoped<BlockedPeriodsEndpoint>();
    }

    private static void AddPolicies(WebApplicationBuilder builder)
    {
        builder.Services.AddGoogleGroups();
        builder.Services.AddSingleton(PolicyBudgets.Default);
        builder.Services.AddSingleton<AccessPolicyStore>();
        builder.Services.AddSingleton<ApprovedRequestCounter>();
        builder.Services.AddScoped<PolicyGroupCheck>();
        builder.Services.AddScoped<AutomaticApprovalCheck>();
        builder.Services.AddScoped<AutomaticApprovalDecider>();
        builder.Services.AddScoped<AccessPoliciesEndpoint>();
    }

    /// <summary>The named HTTP client lets tests replace Bold. The client can only look users up, never create them.</summary>
    private static void AddBold(WebApplicationBuilder builder)
    {
        builder.Services.AddHttpClient(BoldEndpoints.Client, client => {
                client.BaseAddress = BoldEndpoints.BaseAddress;
                client.Timeout = TimeSpan.FromSeconds(10);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        builder.Services.AddSingleton(BoldBudgets.Default);
        builder.Services.AddTransient<BoldClient>();
        builder.Services.AddScoped<BoldRequesterCheck>();
        builder.Services.AddScoped<LockAccessSynchronizer>();
    }

    private static void AddCors(WebApplicationBuilder builder)
    {
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins")
            .GetChildren().Select(origin => origin.Value).OfType<string>().ToArray();
        if (allowedOrigins.Length == 0 || allowedOrigins.Contains("*")) {
            throw new InvalidOperationException("Cors:AllowedOrigins must contain explicit origins, not '*'.");
        }

        // Bearer tokens only: no cookies, so no credentials.
        builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
            policy.WithOrigins(allowedOrigins).WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Authorization", "Content-Type", "If-Match").WithExposedHeaders(ApiHeaders.TraceId)));
    }
}

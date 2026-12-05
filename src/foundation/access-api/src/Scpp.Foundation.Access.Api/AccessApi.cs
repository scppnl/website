using System.Security.Claims;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.Configuration;
using Scpp.Foundation.Access.Api.Endpoints;
using Scpp.Foundation.Access.Api.Logging;
using Scpp.Foundation.Access.Api.Serialization;
using Scpp.Foundation.Access.Contracts;

namespace Scpp.Foundation.Access.Api;

internal static class AccessApi
{
    internal static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.AddApiLogging();
        builder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.TypeInfoResolverChain.Insert(0, AccessJsonContext.Default));
        builder.AddBearerAuthentication();
        configure?.Invoke(builder);
        builder.Services.AddSingleton(AccessSettings.Load(builder.Configuration, builder.Environment));
        AddCors(builder);

        var app = builder.Build();
        app.UseApiRequestLogging();
        app.UseCors();
        app.UseAuthentication();
        app.UseAuthorization();
        MapEndpoints(app);
        return app;
    }

    private static void MapEndpoints(WebApplication app)
    {
        app.MapGet("/", DummyEndpoint.Get).AllowAnonymous();

        // Resources, not operations: the HTTP method says what happens. Anyone signed in may submit; the rest is for managers.
        var requests = app.MapGroup("/access-requests");
        requests.MapPost("/", (SubmitAccessRequestDto request, ClaimsPrincipal user, CancellationToken cancellationToken) =>
            AccessRequestsEndpoint.PostAsync(request, user, cancellationToken));

        var managed = requests.MapGroup("").RequireAuthorization(AccessPolicies.Manage);
        managed.MapGet("/", (string? status, CancellationToken cancellationToken) =>
            AccessRequestsEndpoint.ListAsync(status, cancellationToken));
        managed.MapGet("/{id}", (string id, CancellationToken cancellationToken) =>
            AccessRequestsEndpoint.GetAsync(id, cancellationToken));
        managed.MapPut("/{id}/decision", (string id, AccessRequestDecisionDto decision, ClaimsPrincipal user, CancellationToken cancellationToken) =>
            AccessRequestDecisionEndpoint.PutAsync(id, decision, user, cancellationToken));
        managed.MapDelete("/{id}/decision", (string id, ClaimsPrincipal user, CancellationToken cancellationToken) =>
            AccessRequestDecisionEndpoint.DeleteAsync(id, user, cancellationToken));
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
            policy.WithOrigins(allowedOrigins).WithMethods("GET", "POST", "PUT", "DELETE").WithHeaders("Authorization", "Content-Type")));
    }
}

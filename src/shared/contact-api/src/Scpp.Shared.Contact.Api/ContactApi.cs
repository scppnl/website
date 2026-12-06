using Scpp.Shared.Api.Hosting.Hosting;
using Scpp.Shared.Api.Hosting.Logging;
using Scpp.Shared.Api.Hosting.Telemetry;
using Scpp.Shared.Contact.Api.Configuration;
using Scpp.Shared.Contact.Api.Endpoints;

namespace Scpp.Shared.Contact.Api;

internal static class ContactApi
{
    internal static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateSlimBuilder(args);
        builder.AddApiLogging();
        builder.AddContactApi();
        configure?.Invoke(builder);
        builder.AddApiTelemetry("contact-api", typeof(ContactApi).Assembly);
        builder.Services.AddSingleton(TurnstileConfiguration.Load(builder.Configuration, builder.Environment));
        builder.Services.AddSingleton(ContactEmailConfiguration.Load(builder.Configuration));
        var app = builder.Build();
        app.UseApiRequestLogging();
        app.UseApiHosting();
        app.UseCors();
        app.MapGet("/", DummyEndpoint.Get);
        app.MapPost("/contact", ContactEndpoint.PostAsync);
        return app;
    }
}

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Scpp.Shared.Api.Authentication;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal static class ManagementHost
{
    internal const string Issuer = "https://auth.example.org";
    internal const string Audience = "https://api.example.org";
    internal const string ManagePermission = "bookings.manage";
    internal const string ManageUrl = "https://example.org/beheer/reserveringen";

    internal static void Configure(WebApplicationBuilder builder, JwksStub? jwks = null)
    {
        builder.Configuration["BOOKING_TURNSTILE_SECRET_KEY"] = "test-secret";
        builder.Configuration["Turnstile:AllowedHostnames:0"] = "blokhutdewildert.nl";
        builder.Configuration["Booking:Firestore:ProjectId"] = "scpp-test-project";
        builder.Configuration["Booking:Auth:Issuer"] = Issuer;
        builder.Configuration["Booking:Auth:Audience"] = Audience;
        builder.Configuration["Booking:ManagePermission"] = ManagePermission;
        builder.Configuration["BookingEmail:From"] = "noreply@scpp.nl";
        builder.Configuration["BookingEmail:To"] = "verhuur@scpp.nl";
        builder.Configuration["BookingEmail:ManageUrl"] = ManageUrl;
        builder.Configuration["BOOKING_GMAIL_OAUTH_JSON"] = "{\"client_id\":\"client\",\"client_secret\":\"secret\",\"refresh_token\":\"refresh\"}";
        var keys = jwks ?? new JwksStub();
        // Applied after the registration of the authentication library, which happens when the API is built and would otherwise win.
        builder.Services.PostConfigure<HttpClientFactoryOptions>(ApiAuthentication.JwksClient,
            options => options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = keys));
    }
}

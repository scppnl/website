using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Scpp.Shared.Api.Authentication;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>The settings every test host of the booking API needs, and the names the test tokens carry.</summary>
internal static class ManagementHost
{
    internal const string Issuer = "https://auth.example.org";
    internal const string Audience = "https://api.example.org";
    internal const string ManagePermission = "bookings.manage";
    internal const string ManageUrl = "https://example.org/beheer/reserveringen";

    /// <summary>Turns reservation WebKeys on, with the settings of the Bold provider: the test locks and the placeholder receiver.</summary>
    internal static void ConfigureWebKeys(WebApplicationBuilder builder)
    {
        builder.Configuration["Booking:WebKeys:Enabled"] = "true";
        builder.Configuration["Booking:WebKeys:OrganizationId"] = BoldWebKeyStub.OrganizationId.ToString();
        builder.Configuration["Booking:WebKeys:LargeFrontDoor"] = BoldWebKeyStub.LargeFrontDoor.ToString();
        builder.Configuration["Booking:WebKeys:SmallFrontDoor"] = BoldWebKeyStub.SmallFrontDoor.ToString();
        builder.Configuration["Booking:WebKeys:BothFrontDoors"] = BoldWebKeyStub.BothFrontDoors.ToString();
        builder.Configuration["Booking:WebKeys:Receiver"] = BoldWebKeyStub.Receiver.ToString();
        builder.Configuration["BOOKING_BOLD_API_KEY_JSON"] = BoldWebKeyStub.ApiKeyJson;
    }

    /// <summary>Configures what the API needs to start: Turnstile, Firestore, mail and authentication, with the key set of the auth API replaced.</summary>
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

using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Scpp.Foundation.Booking.Api.UnitTests;

[TestClass]
public sealed class ManagementAuthenticationTests
{
    private const string Id = ManagementApi.FirstId;

    /// <summary>The only routes a visitor without a token may call.</summary>
    private static readonly string[] AnonymousRoutes = ["GET /", "GET /bookings/availability", "POST /bookings"];

    [TestMethod]
    public async Task OnlyTheRootTheAvailabilityAndTheFormAreOpenAndEveryOtherRouteNeedsTheManagePermission()
    {
        await using var api = await ManagementApi.StartAsync();

        var endpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        Assert.IsNotEmpty(endpoints);
        var open = new List<string>();
        foreach (var endpoint in endpoints) {
            var isOpen = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(data => data.Policy).ToList();
            foreach (var route in RoutesOf(endpoint)) {
                if (isOpen) {
                    open.Add(route);
                } else {
                    CollectionAssert.Contains(policies, "manage-bookings", $"{route} needs the manage permission.");
                }
            }
        }

        CollectionAssert.AreEquivalent(AnonymousRoutes, open, "Exactly these routes are open to anyone without a token.");
    }

    [TestMethod]
    [DataRow("GET", "/bookings")]
    [DataRow("GET", "/bookings/" + Id)]
    [DataRow("PUT", "/bookings/" + Id)]
    [DataRow("PUT", "/bookings/" + Id + "/status")]
    public async Task ManagementRoutesRefuseARequestWithoutAToken(string method, string path)
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(new(method), path, method == "PUT" ? "{}" : null, ifMatch: "\"x\"");

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.AreEqual("unauthorized", await ManagementApi.ErrorCodeAsync(response));
        Assert.IsEmpty(api.Firestore.Requests, "Nothing is read or written for a visitor without a token.");
    }

    [TestMethod]
    [DataRow("GET", "/bookings")]
    [DataRow("GET", "/bookings/" + Id)]
    [DataRow("PUT", "/bookings/" + Id)]
    [DataRow("PUT", "/bookings/" + Id + "/status")]
    public async Task ManagementRoutesRefuseASignedInUserWithoutThePermission(string method, string path)
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(new(method), path, method == "PUT" ? "{}" : null, TestTokens.WithPermissions("access.manage"), "\"x\"");

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.IsEmpty(api.Firestore.Requests);
    }

    [TestMethod]
    public async Task AnExpiredTokenIsRefused()
    {
        await using var api = await ManagementApi.StartAsync();
        var expired = TestTokens.Create(new() { Permissions = [ManagementHost.ManagePermission], NotBefore = TimeSpan.FromMinutes(-10), Lifetime = TimeSpan.FromMinutes(5) });

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings", token: expired);

        Assert.AreEqual(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [TestMethod]
    public async Task AManagerWithAValidTokenCanList()
    {
        await using var api = await ManagementApi.StartAsync();

        using var response = await api.SendAsync(HttpMethod.Get, "/bookings", token: TestTokens.Karin());

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task TheFormStaysOpenWithoutATokenAndAnUnknownRouteStillNeedsOne()
    {
        await using var api = await ManagementApi.StartAsync();

        using var form = await api.SendAsync(HttpMethod.Post, "/bookings", "{}");
        using var unknown = await api.SendAsync(HttpMethod.Get, "/nothing-here");

        Assert.AreEqual(HttpStatusCode.BadRequest, form.StatusCode, "The form is validated: it is not refused for lack of a token.");
        Assert.AreEqual(HttpStatusCode.Unauthorized, unknown.StatusCode);
    }

    private static IEnumerable<string> RoutesOf(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Select(method => $"{method} /{endpoint.RoutePattern.RawText!.Trim('/')}");
}

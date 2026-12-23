using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Scpp.Foundation.Access.Api.Authentication;
using Scpp.Foundation.Access.Api.UnitTests.Testing;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>Read from its routing table, so a route added later cannot be reachable without being listed here (and so tested by the other authorization tests) and without the right policy.</summary>
[TestClass]
public sealed class EndpointAuthorizationTests
{
    [TestMethod]
    public async Task EveryMappedRouteIsOneThatTheAuthorizationTestsWalk()
    {
        await using var host = await AccessTestHost.StartAsync();

        var mapped = host.Routes.SelectMany(Describe).Order().ToArray();

        var tested = AccessRequestRoutes.All
            .Select(route => $"{route.Method.Method} {Template(route.Path.Split('?')[0])}")
            .Append("GET /")
            .Order()
            .ToArray();
        CollectionAssert.AreEqual(tested, mapped);
    }

    [TestMethod]
    public async Task EveryRouteButTheSmokeCheckSubmittingAndTheBlockedPeriodsRequiresTheManagePermission()
    {
        await using var host = await AccessTestHost.StartAsync();

        foreach (var route in host.Routes) {
            var policies = route.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(data => data.Policy).ToArray();
            var anonymous = route.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var description = string.Join(',', Describe(route));
            switch (description) {
                case "GET /":
                    Assert.IsTrue(anonymous, description);
                    break;
                case "POST /access/requests":
                    Assert.IsFalse(anonymous, description);
                    Assert.IsEmpty(policies, "signed in is enough, and it comes from the fallback policy");
                    break;
                case "GET /access/blocked-periods":
                    Assert.IsFalse(anonymous, description);
                    Assert.IsEmpty(policies, "every signed-in member needs the blocked periods, and it comes from the fallback policy");
                    break;
                default:
                    Assert.IsFalse(anonymous, description);
                    CollectionAssert.Contains(policies, AccessPolicies.Manage, description);
                    break;
            }
        }
    }

    private static IEnumerable<string> Describe(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
        return methods.Select(method => $"{method} {endpoint.RoutePattern.RawText!.TrimEnd('/').PadLeft(1, '/')}");
    }

    private static string Template(string path) =>
        path == AccessRequestRoutes.Policy
            ? "/access/policies/{category}"
            : path.Replace(AccessRequestRoutes.UnknownId, "{id}", StringComparison.Ordinal);
}

using System.Net;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>The tests walk this list so a new route cannot skip the access checks.</summary>
internal static class AccessRequestRoutes
{
    internal static readonly (HttpMethod Method, string Path, bool ManagersOnly)[] All =
    [
        (HttpMethod.Post, "/access/requests", false),
        (HttpMethod.Get, BlockedPeriods, false),
        (HttpMethod.Get, "/access/requests", true),
        (HttpMethod.Get, "/access/requests/AbCdEfGhIjKlMnOpQrSt", true),
        (HttpMethod.Put, "/access/requests/AbCdEfGhIjKlMnOpQrSt/decision", true),
        (HttpMethod.Delete, "/access/requests/AbCdEfGhIjKlMnOpQrSt/decision", true),
        (HttpMethod.Put, "/access/requests/AbCdEfGhIjKlMnOpQrSt/lock-access", true),
        (HttpMethod.Get, Policies, true),
        (HttpMethod.Put, Policy, true),
    ];

    internal const string Policies = "/access/policies";

    internal const string Policy = "/access/policies/kamp";

    internal const string BlockedPeriods = "/access/blocked-periods?from=2027-03-01&to=2027-03-31";

    internal const string UnknownId = "AbCdEfGhIjKlMnOpQrSt";

    internal static HttpStatusCode Open(HttpMethod method) => method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.OK;

    /// <summary>Anything but <c>401</c> and <c>403</c> shows the caller got through.</summary>
    internal static HttpStatusCode Allowed(HttpMethod method, string path)
    {
        if (path is BlockedPeriods or Policies or Policy) {
            return HttpStatusCode.OK;
        }

        if (path == "/access/requests") {
            return method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.OK;
        }

        return HttpStatusCode.NotFound;
    }

    internal static IEnumerable<object[]> Every => All.Select(route => new object[] { route.Method.Method, route.Path, route.ManagersOnly });

    internal static IEnumerable<object[]> Paths => All.Select(route => new object[] { route.Method.Method, route.Path });
}

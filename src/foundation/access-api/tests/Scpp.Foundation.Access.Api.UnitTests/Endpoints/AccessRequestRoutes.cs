using System.Net;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>The routes of the API, with who may use them. The tests walk this list so a new route cannot skip the access checks.</summary>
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
    ];

    /// <summary>The blocked periods of a few days, with the query the route needs.</summary>
    internal const string BlockedPeriods = "/access/blocked-periods?from=2027-03-01&to=2027-03-31";

    /// <summary>The id of a request that does not exist, in the shape the API generates.</summary>
    internal const string UnknownId = "AbCdEfGhIjKlMnOpQrSt";

    /// <summary>What a signed-in member who is no manager gets from a route they may use: submitting stores the request, and the blocked periods are read.</summary>
    internal static HttpStatusCode Open(HttpMethod method) => method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.OK;

    /// <summary>
    /// What a caller who may use the route gets while there are no requests: submitting works, the list is empty and the one
    /// request (and its decision) is not there. Anything but <c>401</c> and <c>403</c> shows the caller got through.
    /// </summary>
    internal static HttpStatusCode Allowed(HttpMethod method, string path)
    {
        if (path == BlockedPeriods) {
            return HttpStatusCode.OK;
        }

        if (path == "/access/requests") {
            return method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.OK;
        }

        return HttpStatusCode.NotFound;
    }

    /// <summary>Every route as (method, path, managers only).</summary>
    internal static IEnumerable<object[]> Every => All.Select(route => new object[] { route.Method.Method, route.Path, route.ManagersOnly });

    /// <summary>Every route as (method, path).</summary>
    internal static IEnumerable<object[]> Paths => All.Select(route => new object[] { route.Method.Method, route.Path });
}

using System.Net;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>The routes of the API, with who may use them. The tests walk this list so a new route cannot skip the access checks.</summary>
internal static class AccessRequestRoutes
{
    internal static readonly (HttpMethod Method, string Path, bool ManagersOnly)[] All =
    [
        (HttpMethod.Post, "/access/requests", false),
        (HttpMethod.Get, "/access/requests", true),
        (HttpMethod.Get, "/access/requests/AbCdEfGhIjKlMnOpQrSt", true),
        (HttpMethod.Put, "/access/requests/AbCdEfGhIjKlMnOpQrSt/decision", true),
        (HttpMethod.Delete, "/access/requests/AbCdEfGhIjKlMnOpQrSt/decision", true),
        (HttpMethod.Put, "/access/requests/AbCdEfGhIjKlMnOpQrSt/lock-access", true),
    ];

    /// <summary>The id of a request that does not exist, in the shape the API generates.</summary>
    internal const string UnknownId = "AbCdEfGhIjKlMnOpQrSt";

    /// <summary>
    /// What a caller who may use the route gets while there are no requests: submitting works, the list is empty and the one
    /// request (and its decision) is not there. Anything but <c>401</c> and <c>403</c> shows the caller got through.
    /// </summary>
    internal static HttpStatusCode Allowed(HttpMethod method, string path)
    {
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

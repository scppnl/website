using System.Net;

namespace Scpp.Foundation.Access.Api.UnitTests.Endpoints;

/// <summary>The routes of the API, with who may use them. The tests walk this list so a new route cannot skip the access checks.</summary>
internal static class AccessRequestRoutes
{
    internal static readonly (HttpMethod Method, string Path, bool ManagersOnly)[] All =
    [
        (HttpMethod.Post, "/access-requests", false),
        (HttpMethod.Get, "/access-requests", true),
        (HttpMethod.Get, "/access-requests/abc123", true),
        (HttpMethod.Put, "/access-requests/abc123/decision", true),
        (HttpMethod.Delete, "/access-requests/abc123/decision", true),
    ];

    /// <summary>What a caller who may use the route gets: the routes that are written answer for real, the others <c>501</c>.</summary>
    internal static HttpStatusCode Allowed(HttpMethod method, string path) =>
        method == HttpMethod.Post && path == "/access-requests" ? HttpStatusCode.Created : HttpStatusCode.NotImplemented;

    /// <summary>Every route as (method, path, managers only).</summary>
    internal static IEnumerable<object[]> Every => All.Select(route => new object[] { route.Method.Method, route.Path, route.ManagersOnly });

    /// <summary>Every route as (method, path).</summary>
    internal static IEnumerable<object[]> Paths => All.Select(route => new object[] { route.Method.Method, route.Path });
}

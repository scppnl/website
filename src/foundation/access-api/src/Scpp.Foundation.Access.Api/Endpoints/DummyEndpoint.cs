using Microsoft.AspNetCore.Http.HttpResults;

namespace Scpp.Foundation.Access.Api.Endpoints;

internal static class DummyEndpoint
{
    internal static ContentHttpResult Get() =>
        TypedResults.Text("Access API", "text/plain", statusCode: StatusCodes.Status200OK);
}

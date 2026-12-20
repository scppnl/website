using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Auth.Api.Tokens;

namespace Scpp.Foundation.Auth.Api.Endpoints;

internal sealed class JwksEndpoint(AccessTokenIssuer issuer)
{
    internal Ok<JwksDto> Get() => TypedResults.Ok(issuer.PublicKeys());
}

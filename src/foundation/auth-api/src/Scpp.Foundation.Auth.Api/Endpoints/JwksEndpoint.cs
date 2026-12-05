using Microsoft.AspNetCore.Http.HttpResults;
using Scpp.Foundation.Auth.Api.Tokens;

namespace Scpp.Foundation.Auth.Api.Endpoints;

/// <summary>Publishes the public keys that verify access tokens, so other APIs can validate them offline.</summary>
internal sealed class JwksEndpoint(AccessTokenIssuer issuer)
{
    internal Ok<JwksDto> Get() => TypedResults.Ok(issuer.PublicKeys());
}

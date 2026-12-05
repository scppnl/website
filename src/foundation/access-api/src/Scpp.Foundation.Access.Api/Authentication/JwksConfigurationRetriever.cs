using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Scpp.Foundation.Access.Api.Authentication;

/// <summary>
/// Reads the auth API's JSON Web Key Set as the signing keys of an issuer. The auth API has no discovery document, so
/// the issuer is fixed here instead of being read from one.
/// </summary>
internal sealed class JwksConfigurationRetriever(string issuer) : IConfigurationRetriever<OpenIdConnectConfiguration>
{
    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(
        string address, IDocumentRetriever retriever, CancellationToken cancel)
    {
        var keys = new JsonWebKeySet(await retriever.GetDocumentAsync(address, cancel));
        var configuration = new OpenIdConnectConfiguration { Issuer = issuer, JwksUri = address };
        foreach (var key in keys.GetSigningKeys()) {
            configuration.SigningKeys.Add(key);
        }

        return configuration;
    }
}

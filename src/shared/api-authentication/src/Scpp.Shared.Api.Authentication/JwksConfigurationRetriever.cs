using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Scpp.Shared.Api.Authentication;

/// <summary>The auth API has no discovery document, so the issuer is fixed here instead of being read from one.</summary>
internal sealed class JwksConfigurationRetriever(string issuer) : IConfigurationRetriever<OpenIdConnectConfiguration>
{
    public async Task<OpenIdConnectConfiguration> GetConfigurationAsync(
        string address, IDocumentRetriever retriever, CancellationToken cancel)
    {
        var keys = new JsonWebKeySet(await retriever.GetDocumentAsync(address, cancel));
        var configuration = new OpenIdConnectConfiguration { Issuer = issuer, JwksUri = address };
        foreach (var key in keys.Keys.Where(IsSigningKeyOfTheAuthApi)) {
            configuration.SigningKeys.Add(key);
        }

        return configuration;
    }

    /// <summary>Any other key in the set (another curve, an RSA or symmetric key, a key meant for encryption) can never verify one of the auth API's tokens.</summary>
    private static bool IsSigningKeyOfTheAuthApi(JsonWebKey key) =>
        !string.IsNullOrEmpty(key.Kid) &&
        key.Kty == JsonWebAlgorithmsKeyTypes.EllipticCurve &&
        key.Crv == JsonWebKeyECTypes.P256 &&
        (key.Use is null or "" or JsonWebKeyUseNames.Sig) &&
        (key.Alg is null or "" or SecurityAlgorithms.EcdsaSha256);
}

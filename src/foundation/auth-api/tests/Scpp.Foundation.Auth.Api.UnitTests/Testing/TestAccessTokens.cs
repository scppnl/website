using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Scpp.Foundation.Auth.Api.UnitTests.Testing;

/// <summary>Verifies an issued access token the way another API would: with the public keys from the JWKS only.</summary>
internal static class TestAccessTokens
{
    internal static async Task<TokenValidationResult> ValidateAsync(AuthTestHost host, string token, DateTime? now = null)
    {
        using var response = await host.GetAsync("/auth/jwks");
        var keys = new JsonWebKeySet(await response.Content.ReadAsStringAsync()).GetSigningKeys();
        return await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = "https://" + AuthTestHost.ApiHost,
            ValidAudience = AuthTestHost.TokenAudience,
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
            ValidTypes = ["at+jwt"],
            IssuerSigningKeys = keys,
            RequireSignedTokens = true,
            ValidateLifetime = true,
            LifetimeValidator = (notBefore, expires, _, _) => notBefore <= (now ?? DateTime.UtcNow) && (now ?? DateTime.UtcNow) < expires,
        });
    }

    internal static async Task<string> ReadTokenAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("accessToken").GetString()!;
    }

    internal static string TamperPayload(string token)
    {
        var parts = token.Split('.');
        var payload = parts[1].ToCharArray();
        payload[5] = payload[5] == 'A' ? 'B' : 'A';
        return $"{parts[0]}.{new string(payload)}.{parts[2]}";
    }

    internal static bool IsFixedWidthSignature(string token) =>
        Base64UrlEncoder.DecodeBytes(token.Split('.')[2]).Length == 64;
}

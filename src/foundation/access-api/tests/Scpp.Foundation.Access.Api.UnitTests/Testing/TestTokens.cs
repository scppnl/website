using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>Builds access tokens as the auth API would, and the broken variants an attacker or a bug could produce.</summary>
internal static class TestTokens
{
    internal static string Valid(TokenSpec? spec = null) => Create(spec ?? new TokenSpec());

    internal static string Manager(params string[] otherPermissions) =>
        Create(new TokenSpec { Permissions = [AccessTestHost.ManagePermission, .. otherPermissions] });

    internal static string WithPermissions(params string[] permissions) => Create(new TokenSpec { Permissions = permissions });

    internal static string Create(TokenSpec spec)
    {
        var key = spec.SignedWithPublishedKey ? TestKeys.Published : TestKeys.Unpublished;
        var keyId = spec.SignedWithPublishedKey ? TestKeys.PublishedKeyId : TestKeys.UnpublishedKeyId;
        var now = DateTime.UtcNow;
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = spec.Issuer,
            Audience = spec.Audience,
            TokenType = spec.Type,
            NotBefore = now + spec.NotBefore,
            IssuedAt = now + spec.NotBefore,
            Expires = now + spec.NotBefore + spec.Lifetime,
            Claims = Claims(spec),
            SigningCredentials = new SigningCredentials(new ECDsaSecurityKey(key) { KeyId = keyId }, SecurityAlgorithms.EcdsaSha256),
        });
    }

    /// <summary>Signed with a shared secret instead of the auth API's key, as a forger who knows the algorithm might try.</summary>
    internal static string SignedWithASharedSecret() =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = AccessTestHost.Issuer,
            Audience = AccessTestHost.Audience,
            TokenType = "at+jwt",
            Expires = DateTime.UtcNow.AddMinutes(5),
            Claims = Claims(new TokenSpec { Permissions = [AccessTestHost.ManagePermission] }),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) { KeyId = TestKeys.PublishedKeyId }, SecurityAlgorithms.HmacSha256),
        });

    /// <summary>A token that claims <c>alg: none</c> and carries no signature.</summary>
    internal static string Unsigned()
    {
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"at+jwt"}""");
        var payload = Base64UrlEncoder.Encode(Encoding.UTF8.GetString(Payload(Valid(new TokenSpec { Permissions = [AccessTestHost.ManagePermission] }))));
        return $"{header}.{payload}.";
    }

    /// <summary>A real token with one character of its payload changed, so its signature no longer matches.</summary>
    internal static string TamperedPayload()
    {
        var parts = Manager().Split('.');
        var payload = parts[1].ToCharArray();
        payload[5] = payload[5] == 'A' ? 'B' : 'A';
        return $"{parts[0]}.{new string(payload)}.{parts[2]}";
    }

    private static Dictionary<string, object> Claims(TokenSpec spec)
    {
        var claims = new Dictionary<string, object>
        {
            ["sub"] = spec.Subject,
            ["permissions"] = spec.Permissions.ToArray(),
        };
        if (spec.Email is not null) {
            claims["email"] = spec.Email;
        }

        if (spec.Name is not null) {
            claims["name"] = spec.Name;
        }

        return claims;
    }

    private static byte[] Payload(string token) => Base64UrlEncoder.DecodeBytes(token.Split('.')[1]);
}

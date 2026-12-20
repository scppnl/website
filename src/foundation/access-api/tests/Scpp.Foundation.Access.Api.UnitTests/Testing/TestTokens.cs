using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal static class TestTokens
{
    internal static string Valid(TokenSpec? spec = null) => Create(spec ?? new TokenSpec());

    internal static string Manager(params string[] otherPermissions) =>
        Create(new TokenSpec { Permissions = [AccessTestHost.ManagePermission, .. otherPermissions] });

    internal static string ManagerNamed(string email, string name) =>
        Create(new TokenSpec { Email = email, Name = name, Permissions = [AccessTestHost.ManagePermission] });

    internal static string Karin() => ManagerNamed("karin@scpp.nl", "Karin Willems");

    internal static string WithPermissions(params string[] permissions) => Create(new TokenSpec { Permissions = permissions });

    internal static string Create(TokenSpec spec)
    {
        var key = spec.SignedWithPublishedKey ? TestKeys.Published : TestKeys.Unpublished;
        var keyId = spec.KeyId == TokenSpec.DefaultKeyId
            ? spec.SignedWithPublishedKey ? TestKeys.PublishedKeyId : TestKeys.UnpublishedKeyId
            : spec.KeyId;
        var now = DateTime.UtcNow;
        var claims = Claims(spec);
        if (spec.ExtraAudience is not null) {
            claims["aud"] = new[] { spec.Audience, spec.ExtraAudience };
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = spec.Issuer,
            Audience = spec.ExtraAudience is null ? spec.Audience : null,
            TokenType = spec.Type,
            NotBefore = now + spec.NotBefore,
            IssuedAt = now + (spec.IssuedAt ?? spec.NotBefore),
            Expires = now + spec.NotBefore + spec.Lifetime,
            Claims = claims,
            AdditionalHeaderClaims = spec.EmbedsItsOwnKey ? OwnKeyHeaders(key) : null,
            SigningCredentials = new SigningCredentials(new ECDsaSecurityKey(key) { KeyId = keyId }, SecurityAlgorithms.EcdsaSha256),
        });
    }

    private static Dictionary<string, object> OwnKeyHeaders(ECDsa key)
    {
        var point = key.ExportParameters(false).Q;
        return new Dictionary<string, object>
        {
            ["jwk"] = new Dictionary<string, object>
            {
                ["kty"] = "EC", ["crv"] = "P-256", ["use"] = "sig", ["alg"] = "ES256", ["kid"] = "attacker",
                ["x"] = Base64UrlEncoder.Encode(point.X!), ["y"] = Base64UrlEncoder.Encode(point.Y!),
            },
            ["jku"] = "https://evil.example.org/jwks",
        };
    }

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

    internal static string Unsigned()
    {
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"at+jwt"}""");
        var payload = Base64UrlEncoder.Encode(Encoding.UTF8.GetString(Payload(Valid(new TokenSpec { Permissions = [AccessTestHost.ManagePermission] }))));
        return $"{header}.{payload}.";
    }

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
            ["permissions"] = spec.Permissions.ToArray(),
        };
        if (spec.Subject is not null) {
            claims["sub"] = spec.Subject;
        }

        if (spec.TokenId is not null) {
            claims["jti"] = spec.TokenId;
        }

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

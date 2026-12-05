using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Scpp.Foundation.Auth.Api.Configuration;

namespace Scpp.Foundation.Auth.Api.Tokens;

/// <summary>
/// Signs short-lived JWT access tokens (RFC 9068 shape, ES256) and describes the public keys. The token is
/// assembled by hand with <see cref="Utf8JsonWriter"/>, so it needs no reflection and stays Native AOT compatible.
/// </summary>
internal sealed class AccessTokenIssuer(TokenSigningKeyRing keys, AuthSettings settings, TokenSettings tokenSettings)
{
    internal const string Type = "at+jwt";
    internal const string Algorithm = "ES256";

    private string Issuer => settings.ApiOrigin.GetLeftPart(UriPartial.Authority);

        internal string Issue(AccessTokenGrant grant)
    {
        var signingInput = Base64Url.EncodeToString(WriteHeader()) + "." + Base64Url.EncodeToString(WritePayload(grant));
        var signature = keys.ActiveKey.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return signingInput + "." + Base64Url.EncodeToString(signature);
    }

    /// <summary>Every key of the ring, so tokens from before a rotation can still be verified.</summary>
    internal JwksDto PublicKeys() => new()
    {
        Keys = keys.Keys
            .OrderBy(key => key.Key, StringComparer.Ordinal)
            .Select(key => ToJwk(key.Key, key.Value))
            .ToArray(),
    };

    private static JwkDto ToJwk(string id, ECDsa key)
    {
        var point = key.ExportParameters(false).Q;
        return new()
        {
            Kty = "EC",
            Crv = "P-256",
            Use = "sig",
            Alg = Algorithm,
            Kid = id,
            XCoordinate = Base64Url.EncodeToString(point.X),
            YCoordinate = Base64Url.EncodeToString(point.Y),
        };
    }

    private byte[] WriteHeader()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteString("alg", Algorithm);
            writer.WriteString("typ", Type);
            writer.WriteString("kid", keys.ActiveKeyId);
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private byte[] WritePayload(AccessTokenGrant grant)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WriteString("iss", Issuer);
            writer.WriteString("aud", tokenSettings.AudienceValue);
            WriteUser(writer, grant);
            WritePermissions(writer, grant.Permissions);
            writer.WriteNumber("iat", grant.IssuedAt.ToUnixTimeSeconds());
            writer.WriteNumber("nbf", grant.IssuedAt.ToUnixTimeSeconds());
            writer.WriteNumber("exp", grant.ExpiresAt.ToUnixTimeSeconds());
            writer.WriteString("jti", Guid.NewGuid().ToString("N"));
            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }

    private static void WriteUser(Utf8JsonWriter writer, AccessTokenGrant grant)
    {
        writer.WriteString("sub", grant.Session.Subject);
        writer.WriteString("email", grant.Session.Email);
        if (!string.IsNullOrWhiteSpace(grant.Session.Name)) {
            writer.WriteString("name", grant.Session.Name);
        }
    }

    private static void WritePermissions(Utf8JsonWriter writer, IReadOnlyList<string> permissions)
    {
        writer.WriteStartArray("permissions");
        foreach (var permission in permissions) {
            writer.WriteStringValue(permission);
        }

        writer.WriteEndArray();
    }
}

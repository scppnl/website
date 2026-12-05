using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Scpp.Foundation.Auth.Api.Serialization;

namespace Scpp.Foundation.Auth.Api.Configuration;

/// <summary>
/// Rotatable ECDSA P-256 keys that sign access tokens. New tokens use the active key; every listed key is
/// published in the JWKS, so tokens signed by an older key stay valid until they expire.
/// </summary>
internal sealed partial class TokenSigningKeyRing
{
    private const string CurveOid = "1.2.840.10045.3.1.7";

    private const string ConfigurationError =
        "Configure AUTH_TOKEN_SIGNING_KEYS as JSON with activeKeyId and keys (base64 PKCS#8 private keys on curve P-256).";

    private TokenSigningKeyRing(string activeKeyId, IReadOnlyDictionary<string, ECDsa> keys)
    {
        ActiveKeyId = activeKeyId;
        Keys = keys;
    }

    internal string ActiveKeyId { get; }

    internal IReadOnlyDictionary<string, ECDsa> Keys { get; }

    internal ECDsa ActiveKey => Keys[ActiveKeyId];

    internal static TokenSigningKeyRing Load(string? json)
    {
        TokenSigningKeyRingDocument? document;
        try {
            document = string.IsNullOrWhiteSpace(json)
                ? null
                : JsonSerializer.Deserialize(json, AuthJsonContext.Default.TokenSigningKeyRingDocument);
        } catch (JsonException) {
            throw new InvalidOperationException(ConfigurationError);
        }

        if (document?.ActiveKeyId is null || document.Keys is not { Count: > 0 } ||
            !document.Keys.ContainsKey(document.ActiveKeyId)) {
            throw new InvalidOperationException(ConfigurationError);
        }

        var keys = new Dictionary<string, ECDsa>(StringComparer.Ordinal);
        foreach (var (id, encoded) in document.Keys) {
            keys[id] = KeyId().IsMatch(id) ? ReadKey(encoded) : throw new InvalidOperationException(ConfigurationError);
        }

        return new(document.ActiveKeyId, keys);
    }

    private static ECDsa ReadKey(string encoded)
    {
        var key = ECDsa.Create();
        try {
            key.ImportPkcs8PrivateKey(Convert.FromBase64String(encoded), out _);
            if (key.ExportParameters(false).Curve.Oid.Value != CurveOid) {
                throw new InvalidOperationException(ConfigurationError);
            }

            return key;
        } catch (Exception exception) when (exception is FormatException or CryptographicException) {
            key.Dispose();
            throw new InvalidOperationException(ConfigurationError);
        }
    }

    [GeneratedRegex(@"\A[A-Za-z0-9._-]{1,64}\z")]
    private static partial Regex KeyId();
}

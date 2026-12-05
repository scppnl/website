using System.Security.Cryptography;
using Scpp.Foundation.Auth.Api.Configuration;
using Scpp.Foundation.Auth.Api.UnitTests.Testing;

namespace Scpp.Foundation.Auth.Api.UnitTests.Configuration;

[TestClass]
public sealed class TokenSigningKeyRingTests
{
    [TestMethod]
    public void ValidRingExposesTheActiveKeyAndEveryKey()
    {
        var ring = TokenSigningKeyRing.Load(AuthTestHost.TokenKeyRing);

        Assert.AreEqual("t2", ring.ActiveKeyId);
        CollectionAssert.AreEquivalent(new[] { "t1", "t2" }, ring.Keys.Keys.ToArray());
        Assert.AreSame(ring.Keys["t2"], ring.ActiveKey);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("not json")]
    [DataRow("{}")]
    [DataRow("{\"activeKeyId\":\"t1\",\"keys\":{}}")]
    [DataRow("{\"activeKeyId\":\"missing\",\"keys\":{\"t1\":\"AAAA\"}}")]
    [DataRow("{\"activeKeyId\":\"t1\",\"keys\":{\"t1\":\"not base64!\"}}")]
    [DataRow("{\"activeKeyId\":\"t1\",\"keys\":{\"t1\":\"AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=\"}}")]
    [DataRow("{\"activeKeyId\":\"bad id\",\"keys\":{\"bad id\":\"AAAA\"}}")]
    public void InvalidRingIsRejected(string? json)
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => TokenSigningKeyRing.Load(json));
    }

    [TestMethod]
    public void KeyOnAnotherCurveIsRejectedWithoutEchoingIt()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var encoded = Convert.ToBase64String(key.ExportPkcs8PrivateKey());

        var exception = Assert.ThrowsExactly<InvalidOperationException>(() =>
            TokenSigningKeyRing.Load($"{{\"activeKeyId\":\"t1\",\"keys\":{{\"t1\":\"{encoded}\"}}}}"));

        Assert.DoesNotContain(encoded, exception.Message);
    }
}

using System.Security.Cryptography;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

internal static class TestKeys
{
    internal const string PublishedKeyId = "test-1";
    internal const string UnpublishedKeyId = "test-unpublished";

    internal static ECDsa Published { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    internal static ECDsa Unpublished { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);
}

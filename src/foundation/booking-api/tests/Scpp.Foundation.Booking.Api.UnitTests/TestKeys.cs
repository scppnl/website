using System.Security.Cryptography;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>Signing keys for the tests: one the auth API "publishes" and one it does not.</summary>
internal static class TestKeys
{
    internal const string PublishedKeyId = "test-1";
    internal const string UnpublishedKeyId = "test-unpublished";

    internal static ECDsa Published { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    internal static ECDsa Unpublished { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);
}

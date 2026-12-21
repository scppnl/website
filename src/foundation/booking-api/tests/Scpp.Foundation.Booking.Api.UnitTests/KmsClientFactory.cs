using Scpp.Foundation.Booking.Api.WebKeys;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal sealed class KmsClientFactory(HttpMessageHandler kms) : IHttpClientFactory
{
    private readonly MetadataServerStub metadata = new();

    public HttpClient CreateClient(string name) => name switch
    {
        CloudKmsWebKeyProtection.RestClient => new HttpClient(kms, disposeHandler: false),
        CloudKmsWebKeyProtection.MetadataClient => new HttpClient(metadata, disposeHandler: false),
        _ => throw new ArgumentException($"Unexpected client {name}", nameof(name)),
    };
}

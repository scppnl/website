namespace Scpp.Shared.Api.Hosting.UnitTests.Google;

/// <summary>Answers only the synchronous <see cref="HttpClient.Send(HttpRequestMessage)"/>, as the OTLP exporter sends.</summary>
public sealed class SyncStubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Requests) {
            Requests.Add(request);
        }

        return respond(request);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The exporter must not use the asynchronous path.");
}

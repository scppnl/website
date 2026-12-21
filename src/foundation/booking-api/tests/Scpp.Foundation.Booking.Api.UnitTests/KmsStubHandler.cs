using System.Net;
using System.Text;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>Records the Cloud KMS requests and answers each with the next queued response.</summary>
internal sealed class KmsStubHandler : HttpMessageHandler
{
    private readonly Queue<(HttpStatusCode Status, string Body)> responses = new();

    internal List<KmsRecordedRequest> Requests { get; } = [];

    internal void Respond(HttpStatusCode status, string body) => responses.Enqueue((status, body));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(new(request.RequestUri, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
        var (status, body) = responses.Dequeue();
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}

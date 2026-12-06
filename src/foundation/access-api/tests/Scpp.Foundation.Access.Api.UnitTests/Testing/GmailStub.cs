using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

namespace Scpp.Foundation.Access.Api.UnitTests.Testing;

/// <summary>Stands in for Google's OAuth and Gmail endpoints: it accepts messages and keeps them, as long as it is told to.</summary>
internal sealed class GmailStub : HttpMessageHandler
{
    private readonly ConcurrentQueue<SentMail> mail = new();
    private int messages;
    private int tokenRequests;

    /// <summary>Every message Gmail accepted, in order.</summary>
    internal IReadOnlyList<SentMail> Mail => [.. mail];

    internal int TokenRequests => Volatile.Read(ref tokenRequests);

    /// <summary>Runs while a message is on its way, to let something else happen in between, such as another manager deciding.</summary>
    internal Action? OnSend { get; set; }

    internal Func<CancellationToken, Task>? BeforeSendAsync { get; set; }

    /// <summary>The answers of the next Gmail sends, in order, instead of accepting; after that it accepts again.</summary>
    internal ConcurrentQueue<HttpStatusCode> SendAnswers { get; } = new();

    internal void RejectNext(int count = 1)
    {
        for (var index = 0; index < count; index++) {
            SendAnswers.Enqueue(HttpStatusCode.Forbidden);
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri!.Host == "oauth2.googleapis.com") {
            Interlocked.Increment(ref tokenRequests);
            return new(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"access","expires_in":3600,"token_type":"Bearer"}""") };
        }

        Assert.AreEqual("Bearer access", request.Headers.Authorization?.ToString());
        if (SendAnswers.TryDequeue(out var status) && status != HttpStatusCode.OK) {
            return new(status) { Content = new StringContent("private provider body") };
        }

        if (BeforeSendAsync is { } beforeSend) {
            await beforeSend(cancellationToken);
        }

        OnSend?.Invoke();
        using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
        mail.Enqueue(SentMail.Parse(body.RootElement.GetProperty("raw").GetString()!));
        return new(HttpStatusCode.OK) { Content = new StringContent($$"""{"id":"gmail-{{Interlocked.Increment(ref messages)}}"}""") };
    }
}

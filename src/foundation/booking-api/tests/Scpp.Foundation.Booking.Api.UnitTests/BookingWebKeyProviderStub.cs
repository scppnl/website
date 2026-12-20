using Scpp.Foundation.Booking.Api.WebKeys;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal sealed class BookingWebKeyProviderStub : IBookingWebKeyProvider
{
    internal List<WebKeyRequest> Issues { get; } = [];
    internal List<string> Revocations { get; } = [];

    /// <summary>When set, the provider cannot issue a key: it answers without a URL.</summary>
    internal bool Fail { get; set; }

    /// <summary>When set, the provider throws, which a real one must not do. The workflow still treats it as a failure.</summary>
    internal bool Throw { get; set; }

    internal bool FailRevocation { get; set; }
    internal Func<Task>? WaitBeforeIssuing { get; set; }

    public async Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, CancellationToken cancellationToken)
    {
        Issues.Add(request);
        if (WaitBeforeIssuing is { } wait) {
            await wait().WaitAsync(cancellationToken);
        }

        if (Throw) {
            throw new InvalidOperationException("The provider broke.");
        }

        return Fail ? new(Url: null) : new($"https://keys.example.org/{request.Reference.Split(':')[^1]}");
    }

    public Task<bool> RevokeAsync(string reference, CancellationToken cancellationToken)
    {
        Revocations.Add(reference);
        return Task.FromResult(!FailRevocation);
    }

    public bool IsWebKeyUrl(Uri url) => url.Host == "keys.example.org";
}

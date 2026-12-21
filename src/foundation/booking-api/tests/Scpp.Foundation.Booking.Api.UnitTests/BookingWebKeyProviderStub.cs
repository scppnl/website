using Scpp.Foundation.Booking.Api.WebKeys;

namespace Scpp.Foundation.Booking.Api.UnitTests;

internal sealed class BookingWebKeyProviderStub : IBookingWebKeyProvider
{
    internal List<WebKeyRequest> Issues { get; } = [];
    internal List<string> Revocations { get; } = [];

    /// <summary>Every issue and revocation in the order the workflow made them, as "issue:" or "revoke:" and the reference.</summary>
    internal List<string> Calls { get; } = [];
    internal List<long?> RevokedShareIds { get; } = [];
    internal List<long?> RevokedReceiverIds { get; } = [];
    internal List<long?> KnownReceivers { get; } = [];

    /// <summary>When set, the provider cannot issue a key: it answers without a URL.</summary>
    internal bool Fail { get; set; }

    /// <summary>When set, the provider cannot make the receiver.</summary>
    internal bool FailReceiver { get; set; }

    /// <summary>When set, the provider throws, which a real one must not do. The workflow still treats it as a failure.</summary>
    internal bool Throw { get; set; }

    internal bool FailRevocation { get; set; }
    internal Func<Task>? WaitBeforeIssuing { get; set; }
    internal Func<Task>? WaitBeforeRevoking { get; set; }

    public Task<long?> EnsureReceiverAsync(WebKeyRequest request, long? knownReceiverId, CancellationToken cancellationToken)
    {
        KnownReceivers.Add(knownReceiverId);
        return Task.FromResult<long?>(FailReceiver ? null : knownReceiverId ?? 6000 + Issues.Count + KnownReceivers.Count);
    }

    public async Task<WebKeyIssueResult> IssueAsync(WebKeyRequest request, long receiverId, CancellationToken cancellationToken)
    {
        Issues.Add(request);
        Calls.Add($"issue:{request.Reference}");
        if (WaitBeforeIssuing is { } wait) {
            await wait().WaitAsync(cancellationToken);
        }

        if (Throw) {
            throw new InvalidOperationException("The provider broke.");
        }

        return Fail ? new(Url: null) : new($"https://keys.example.org/{request.Reference.Split(':')[^1]}", 7000 + Issues.Count);
    }

    public async Task<bool> RevokeAsync(string reference, string bookingId, long? shareId, long? receiverId, CancellationToken cancellationToken)
    {
        Revocations.Add(reference);
        Calls.Add($"revoke:{reference}");
        RevokedShareIds.Add(shareId);
        RevokedReceiverIds.Add(receiverId);
        if (WaitBeforeRevoking is { } wait) {
            await wait().WaitAsync(cancellationToken);
        }

        return !FailRevocation;
    }

    public bool IsWebKeyUrl(Uri url) => url.Host == "keys.example.org";
}

using Scpp.Foundation.Booking.Api.WebKeys;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>Hands out the given suffixes in order, so that a test decides which ones repeat.</summary>
internal sealed class QueuedWebKeySuffixes(params string[] suffixes) : WebKeySuffixes
{
    private readonly Queue<string> queue = new(suffixes);

    internal override string Next() => queue.Dequeue();
}

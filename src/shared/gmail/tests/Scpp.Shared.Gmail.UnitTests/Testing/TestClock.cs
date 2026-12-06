namespace Scpp.Shared.Gmail.UnitTests.Testing;

internal sealed class TestClock : TimeProvider
{
    internal DateTimeOffset Now { get; set; } = new(2027, 6, 4, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}

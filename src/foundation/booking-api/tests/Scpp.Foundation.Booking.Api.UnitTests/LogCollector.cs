using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>Collects what a test host logs, to check that nothing personal ends up in it.</summary>
internal sealed class LogCollector : ILogEventSink
{
    private readonly ConcurrentQueue<LogEvent> events = new();

    public void Emit(LogEvent logEvent) => events.Enqueue(logEvent);

    /// <summary>Everything that was logged, as one text: messages, properties and exceptions.</summary>
    internal string Text() => string.Join('\n', events.Select(logEvent =>
        logEvent.RenderMessage() + " " + string.Join(' ', logEvent.Properties.Select(pair => $"{pair.Key}={pair.Value}")) + " " + logEvent.Exception));
}

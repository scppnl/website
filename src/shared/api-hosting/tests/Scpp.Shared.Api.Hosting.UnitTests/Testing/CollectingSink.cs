using Serilog.Core;
using Serilog.Events;

namespace Scpp.Shared.Api.Hosting.UnitTests.Testing;

public sealed class CollectingSink : ILogEventSink
{
    private readonly List<LogEvent> events = [];

    public IReadOnlyList<LogEvent> Events
    {
        get
        {
            lock (events) {
                return [.. events];
            }
        }
    }

    public void Emit(LogEvent logEvent)
    {
        lock (events) {
            events.Add(logEvent);
        }
    }
}

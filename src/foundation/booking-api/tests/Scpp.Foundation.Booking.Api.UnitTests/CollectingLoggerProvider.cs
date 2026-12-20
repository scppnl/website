using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Scpp.Foundation.Booking.Api.UnitTests;

/// <summary>Collects what is logged through Microsoft.Extensions.Logging, rendered with its properties.</summary>
internal sealed class CollectingLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentQueue<string> lines = new();

    internal string Text => string.Join('\n', lines);

    public ILogger CreateLogger(string categoryName) => new CollectingLogger(lines);

    public void Dispose()
    {
    }

    private sealed class CollectingLogger(ConcurrentQueue<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var properties = state is IEnumerable<KeyValuePair<string, object?>> pairs ? string.Join(' ', pairs.Select(pair => $"{pair.Key}={pair.Value}")) : "";
            lines.Enqueue($"{logLevel}: {formatter(state, exception)} {properties} {exception}");
        }
    }
}

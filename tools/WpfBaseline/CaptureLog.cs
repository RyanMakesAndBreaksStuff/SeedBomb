using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using SeedBomb.ViewModels.Controls;

namespace SeedBomb.WpfBaseline;

internal sealed class CaptureLog : ILoggerProvider
{
    private readonly ConcurrentQueue<Entry> _entries = new();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _entries);
    public void Dispose() { }

    public void Verify(bool firstRun)
    {
        var unexpected = new List<Entry>();
        var expectedCount = 0;
        foreach (var entry in _entries)
        {
            if (firstRun
                && entry.Category == typeof(EntitySelectorViewModel).FullName
                && entry.Level == LogLevel.Error
                && entry.Message == "Failed to load entity list"
                && entry.Exception is InvalidOperationException { Message: Fakes.DataverseConnection.NotSignedIn })
            {
                expectedCount++;
            }
            else
            {
                unexpected.Add(entry);
            }
        }

        if (unexpected.Count > 0)
            throw new InvalidOperationException("Capture logged warnings or errors:\n" +
                string.Join("\n", unexpected.Select(entry =>
                    $"{entry.Level} {entry.Category}: {entry.Message} {entry.Exception}")));
        if (firstRun && expectedCount != 1)
            throw new InvalidOperationException($"Expected one signed-out entity-list error, logged {expectedCount}.");
    }

    private sealed record Entry(string Category, LogLevel Level, string Message, Exception? Exception);

    private sealed class Logger(string category, ConcurrentQueue<Entry> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and < LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
                entries.Enqueue(new(category, logLevel, formatter(state, exception), exception));
        }
    }
}

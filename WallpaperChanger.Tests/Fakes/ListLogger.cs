using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace WallpaperChanger.Tests.Fakes;

/// <summary>
/// 書いたログの文言を覚えておく ILogger。ログが出たか・出なかったかを確かめるために使う。
/// </summary>
internal sealed class ListLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<string> _messages = new();

    /// <summary>書いたログの文言（書いた順）。</summary>
    public IReadOnlyCollection<string> Messages => [.. _messages];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        ArgumentNullException.ThrowIfNull(formatter);
        _messages.Enqueue(formatter(state, exception));
    }
}

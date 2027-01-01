using System.Threading.Channels;

using TestUI.Contracts;

namespace TestUI.Engine;

/// <summary>The ordered stream of events that leaves the engine.</summary>
internal sealed class EventStream(TimeProvider timeProvider) : IEngineLog
{
    private const int Capacity = 256;

    private readonly Channel<EngineEvent> _channel = Channel.CreateBounded<EngineEvent>(
        new BoundedChannelOptions(Capacity) { SingleReader = true });

    public ChannelReader<EngineEvent> Reader => _channel.Reader;

    public ValueTask PublishAsync(EngineEvent engineEvent, CancellationToken cancellationToken)
    {
        return _channel.Writer.WriteAsync(engineEvent, cancellationToken);
    }

    public ValueTask WriteAsync(LogSeverity severity, string source, string message, CancellationToken cancellationToken)
    {
        return WriteAsync(severity, source, message, location: null, cancellationToken);
    }

    public ValueTask WriteAsync(LogSeverity severity, string source, string message, SourceLocation? location, CancellationToken cancellationToken)
    {
        return PublishAsync(new LogWritten(timeProvider.GetLocalNow(), severity, source, message, location), cancellationToken);
    }

    public void Complete()
    {
        _channel.Writer.TryComplete();
    }
}

using System.Threading.Channels;

namespace TestUI.Contracts;

/// <summary>The only way for a user interface to talk to the engine, wherever the engine runs.</summary>
public interface IEngineConnection : IAsyncDisposable
{
    /// <summary>Events in the order they happened. They must be read continuously, or the engine slows down.</summary>
    ChannelReader<EngineEvent> Events { get; }

    /// <summary>Queues a command. The outcome is reported by events.</summary>
    /// <exception cref="ObjectDisposedException">The connection is closed.</exception>
    ValueTask SendAsync(EngineCommand command, CancellationToken cancellationToken = default);
}

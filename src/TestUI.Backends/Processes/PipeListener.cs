using System.IO.Pipes;

namespace TestUI.Backends.Processes;

/// <summary>A named pipe that several processes can connect to, each handled on its own.</summary>
internal sealed class PipeListener : IAsyncDisposable
{
    private static readonly TimeSpan _drainTimeout = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource _stopping = new();
    private readonly List<Task> _connections = [];
    private readonly Func<NamedPipeServerStream, CancellationToken, Task> _onConnected;
    private readonly Task _loop;

    /// <param name="onConnected">Handles a connection. A connection that breaks is not an error.</param>
    public PipeListener(Func<NamedPipeServerStream, CancellationToken, Task> onConnected)
    {
        _onConnected = onConnected;

        // Created here, so that a process started right after can connect.
        var first = Create();
        _loop = Task.Run(() => ListenAsync(first));
    }

    // Short, because a pipe is a file with a limited path length on macOS and Linux.
    public string Name { get; } = $"testui-{Guid.NewGuid():N}"[..23];

    /// <summary>Waits until every process has closed its connection.</summary>
    /// <exception cref="Exception">What a handler threw.</exception>
    public async Task CompleteAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);

        try
        {
            await Task.WhenAll(_connections).WaitAsync(_drainTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            // A process that outlives the command keeps its connection. Its messages no longer matter.
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);
        _stopping.Dispose();
    }

    private NamedPipeServerStream Create()
    {
        return new NamedPipeServerStream(
            Name,
            PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    }

    private async Task ListenAsync(NamedPipeServerStream pipe)
    {
        try
        {
            while (true)
            {
                await pipe.WaitForConnectionAsync(_stopping.Token).ConfigureAwait(false);
                var connected = pipe;
                pipe = Create();
                _connections.Add(Task.Run(() => HandleAsync(connected)));
            }
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task HandleAsync(NamedPipeServerStream pipe)
    {
        await using var ownedPipe = pipe.ConfigureAwait(false);

        try
        {
            await _onConnected(pipe, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
        }
    }
}

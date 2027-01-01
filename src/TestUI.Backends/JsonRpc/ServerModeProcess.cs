using System.ComponentModel;
using System.Net.Sockets;

using Microsoft.Testing.Platform.ServerMode.Client;

using TestUI.Backends.Processes;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.JsonRpc;

/// <summary>
/// A test application started in server mode, and the connections it opened. The official launcher is not used because
/// it accepts no extra arguments and a single connection.
/// </summary>
internal sealed class ServerModeProcess : IAsyncDisposable
{
    private static readonly TimeSpan _connectionTimeout = TimeSpan.FromSeconds(60);

    private readonly ChildProcess _process;
    private readonly TcpListener _listener;
    private readonly List<MtpServerClient> _clients = [];

    private ServerModeProcess(ChildProcess process, TcpListener listener)
    {
        _process = process;
        _listener = listener;
    }

    /// <summary>The connection that accepts requests.</summary>
    public MtpServerClient Client { get; private set; } = null!;

    /// <summary>The process that executes the tests.</summary>
    public int ProcessId => Client.Capabilities?.ServerProcessId ?? _process.Id;

    /// <exception cref="BackendUnavailableException">The application did not connect.</exception>
    /// <exception cref="TestProcessException">The application ended before it connected, usually because of its arguments.</exception>
    public static async Task<ServerModeProcess> StartAsync(
        TestModule testModule,
        TestOptions options,
        IEnumerable<string> arguments,
        Action<MtpServerClient> onConnected,
        CancellationToken cancellationToken)
    {
        var listener = MtpServerConnector.StartLoopbackListener(out var port);
        ServerModeProcess? server = null;

        try
        {
            var (fileName, prefix) = GetCommand(testModule.AssemblyPath);
            var process = ChildProcess.Start(
                fileName,
                [.. prefix, "--server", "--client-port", $"{port}", "--no-banner", .. arguments],
                options.WorkingDirectory ?? Path.GetDirectoryName(testModule.AssemblyPath)!,
                options.Environment);
            server = new ServerModeProcess(process, listener);
            await server.ConnectAsync(onConnected, cancellationToken).ConfigureAwait(false);

            return server;
        }
        catch (Win32Exception exception) when (ApplicationControl.IsBlock(exception))
        {
            // Another backend would start the same blocked file, and report the block less clearly.
            listener.Stop();
            throw new TestProcessException($"{ApplicationControl.Explanation}{Environment.NewLine}{testModule.AssemblyPath}", exception);
        }
        catch (Win32Exception exception)
        {
            listener.Stop();
            throw new BackendUnavailableException($"{testModule.AssemblyPath} could not be started: {exception.Message}", exception);
        }
        catch
        {
            if (server is not null)
            {
                await server.DisposeAsync().ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>Asks the application to exit and waits for it.</summary>
    public async Task ExitAsync(CancellationToken kill)
    {
        try
        {
            await Client.ExitAsync(kill).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is MtpServerClientException or IOException or ObjectDisposedException)
        {
            // It has already closed the connection.
        }

        await _process.WaitForExitAsync(kill).ConfigureAwait(false);
    }

    /// <summary>Waits for the end of an application that closed its connection, and explains it.</summary>
    public async Task<TestProcessException> GetFailureAsync(Exception cause, CancellationToken kill)
    {
        await _process.WaitForExitAsync(kill).ConfigureAwait(false);

        return _process.GetFailure($"The test process ended unexpectedly with exit code {_process.ExitCode}.", cause);
    }

    public async ValueTask DisposeAsync()
    {
        await _process.DisposeAsync().ConfigureAwait(false);
        _listener.Stop();

        foreach (var client in _clients)
        {
            await client.ShutdownAsync().ConfigureAwait(false);
        }
    }

    private static (string FileName, string[] Arguments) GetCommand(string assembly)
    {
        var host = Path.ChangeExtension(assembly, OperatingSystem.IsWindows() ? ".exe" : null);
        var isExecutable = File.Exists(host)
            && (OperatingSystem.IsWindows() || (File.GetUnixFileMode(host) & UnixFileMode.UserExecute) != 0);

        return isExecutable ? (host, []) : ("dotnet", [assembly]);
    }

    /// <summary>
    /// Accepts connections until one that takes requests. Extensions such as TRX reports start a controller process
    /// that connects first, and only sends updates.
    /// </summary>
    private async Task ConnectAsync(Action<MtpServerClient> onConnected, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_connectionTimeout);
        var exit = _process.WaitForExitAsync(CancellationToken.None);

        try
        {
            while (true)
            {
                var accepting = _listener.AcceptTcpClientAsync(timeout.Token).AsTask();

                if (await Task.WhenAny(accepting, exit).ConfigureAwait(false) != accepting)
                {
                    throw _process.GetFailure($"The test process ended with exit code {_process.ExitCode} before running tests.");
                }

                var tcpClient = await accepting.ConfigureAwait(false);
                var connection = MtpServerConnector.CreateConnection(tcpClient, MtpServerConnector.CreateFormatter(), NullMtpClientLogger.Instance);
                var client = new MtpServerClient(connection, new MtpServerClientOptions { ClientName = "TestUI", IsStateful = true });
                _clients.Add(client);
                onConnected(client);
                var capabilities = await client.InitializeAsync(timeout.Token).ConfigureAwait(false);

                if (!capabilities.MultiConnectionProvider)
                {
                    Client = client;
                    return;
                }
            }
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BackendUnavailableException("The test process did not connect in time.", exception);
        }
        catch (MtpServerClientException exception)
        {
            throw new BackendUnavailableException($"The connection to the test process failed: {exception.Message}", exception);
        }
    }
}

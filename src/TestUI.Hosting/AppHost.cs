using TestUI.Backends.Arguments;
using TestUI.Backends.JsonRpc;
using TestUI.Backends.Projects;
using TestUI.Backends.Relay;
using TestUI.Backends.VSTest;
using TestUI.Engine;
using TestUI.Presentation;

namespace TestUI.Hosting;

/// <summary>Assembles the parts of TestUI behind a window. Both applications use it.</summary>
public sealed class AppHost : IAsyncDisposable
{
    private readonly CancellationTokenSource _closing = new();
    private readonly Task _listener;

    private AppHost(MainViewModel viewModel, IUserInterface userInterface, string workingDirectory, Action activate)
    {
        ViewModel = viewModel;
        _listener = Task.Run(() => LaunchChannel.ListenAsync(
            workingDirectory,
            request => userInterface.InvokeAsync(() =>
            {
                activate();
                Launch(request);
            }),
            _closing.Token));
    }

    /// <summary>The view model of the window.</summary>
    public MainViewModel ViewModel { get; }

    /// <summary>Creates the engine and the view model, and opens what the command line asks for.</summary>
    /// <param name="userInterface">The window.</param>
    /// <param name="request">The command line.</param>
    /// <param name="activate">Brings the window to the front when a second launch reuses it.</param>
    public static AppHost Start(IUserInterface userInterface, LaunchRequest request, Action activate)
    {
        ArgumentNullException.ThrowIfNull(userInterface);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(activate);

        var engine = new TestEngine(new DotnetTestArgumentParser(), new DotnetProjectTools(), [new JsonRpcBackend(), new RelayBackend(), new VSTestBackend()], TimeProvider.System);
        var host = new AppHost(new MainViewModel(engine, userInterface, new SettingsStore(SettingsStore.DefaultFile), new CodeEditorLauncher(), TimeProvider.System), userInterface, request.WorkingDirectory, activate);
        host.Launch(request);

        return host;
    }

    /// <summary>Stops the tests and releases everything.</summary>
    public async ValueTask DisposeAsync()
    {
        await _closing.CancelAsync().ConfigureAwait(false);
        await _listener.ConfigureAwait(false);
        await ViewModel.DisposeAsync().ConfigureAwait(false);
        _closing.Dispose();
    }

    private void Launch(LaunchRequest request)
    {
        // Without arguments, the user wants an empty window, not the tests of the current directory.
        if (request.Arguments.Count > 0)
        {
            _ = ViewModel.LaunchAsync(request.WorkingDirectory, request.Arguments);
        }
    }
}

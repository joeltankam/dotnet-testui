using System.Threading.Channels;

using TestUI.Contracts;
using TestUI.Engine.Sessions;
using TestUI.Engine.Workspaces;

namespace TestUI.Engine;

/// <summary>The engine, reachable from the same process.</summary>
public sealed class TestEngine : IEngineConnection
{
    private readonly Channel<EngineCommand> _commands = Channel.CreateUnbounded<EngineCommand>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Dictionary<SessionId, SessionEntry> _sessions = [];
    private readonly IArgumentParser _argumentParser;
    private readonly BackendSelector _backends;
    private readonly EventStream _events;
    private readonly TimeProvider _timeProvider;
    private readonly Workspace _workspace;
    private readonly Task _loop;

    /// <summary>Starts an engine with an empty workspace.</summary>
    /// <param name="argumentParser">Understands command lines.</param>
    /// <param name="projectTools">Reads and builds projects.</param>
    /// <param name="backends">Backends by order of preference.</param>
    /// <param name="timeProvider">Source of time.</param>
    public TestEngine(IArgumentParser argumentParser, IProjectTools projectTools, IReadOnlyList<ITestBackend> backends, TimeProvider timeProvider)
    {
        _argumentParser = argumentParser;
        _timeProvider = timeProvider;
        _events = new EventStream(timeProvider);
        _backends = new BackendSelector(backends, _events);
        _workspace = new Workspace(projectTools, _backends, _events, _shutdown.Token);
        _loop = Task.Run(ProcessAsync, CancellationToken.None);
    }

    /// <inheritdoc />
    public ChannelReader<EngineEvent> Events => _events.Reader;

    /// <inheritdoc />
    public ValueTask SendAsync(EngineCommand command, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(!_commands.Writer.TryWrite(command), this);

        return ValueTask.CompletedTask;
    }

    /// <summary>Kills the running tests and releases everything.</summary>
    public async ValueTask DisposeAsync()
    {
        if (!_commands.Writer.TryComplete())
        {
            return;
        }

        await _shutdown.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);
        await _workspace.DisposeAsync().ConfigureAwait(false);

        foreach (var entry in _sessions.Values)
        {
            await entry.Session.DisposeAsync().ConfigureAwait(false);
        }

        _events.Complete();
        _shutdown.Dispose();
    }

    private async Task ProcessAsync()
    {
        try
        {
            await foreach (var command in _commands.Reader.ReadAllAsync(_shutdown.Token).ConfigureAwait(false))
            {
                await HandleAsync(command).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
    }

    private async Task HandleAsync(EngineCommand command)
    {
        switch (command)
        {
            case Launch launch:
                var launched = GetSession(launch.Session);
                _workspace.Enqueue(token => LaunchAsync(launch, launched, token));
                break;
            case OpenSources open:
                _workspace.Enqueue(token => _workspace.OpenAsync(open.Paths, token));
                break;
            case CloseSources:
                _workspace.Enqueue(_workspace.CloseAsync);
                break;
            case RefreshTests:
                _workspace.Enqueue(_workspace.RefreshAsync);
                break;
            case BuildSources:
                _workspace.Enqueue(_workspace.BuildAndRefreshAsync);
                break;
            case CancelWorkspaceActivity:
                await _workspace.CancelActivityAsync().ConfigureAwait(false);
                break;
            case ImportResults import:
                var importing = GetSession(import.Session);
                _workspace.Enqueue(token => ImportAsync(Path.GetFullPath(import.Path), importing, token));
                break;
            case SetSessionOptions set:
                GetSession(set.Session).Options = set.Options;
                break;
            case SaveSession save when _sessions.TryGetValue(save.Session, out var saved):
                var file = new SessionFile(save.Name, save.Options, [], []);
                _workspace.Enqueue(token => saved.Session.SaveAsync(Path.GetFullPath(save.Path), file with { Sources = _workspace.SourcePaths }, token).AsTask());
                break;
            case DuplicateSession duplicate:
                var original = GetSession(duplicate.Source);
                var copy = GetSession(duplicate.Target);
                copy.Options = original.Options;
                copy.LastRun = original.LastRun;
                try
                {
                    await original.Session.CopyToAsync(copy.Session, duplicate.Tests, _shutdown.Token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    await _events.WriteAsync(LogSeverity.Error, "Session", exception.Message, _shutdown.Token).ConfigureAwait(false);
                }

                break;
            case StartRun start:
                var started = GetSession(start.Session);
                _workspace.Enqueue(token => RunAsync(started, new RunRequest(start.Selection, ApplyFilters: false, start.UntilFailure), token));
                break;
            case RepeatRun repeat when _sessions.TryGetValue(repeat.Session, out var repeated):
                _workspace.Enqueue(token => repeated.LastRun is { } lastRun ? RunAsync(repeated, lastRun, token) : Task.CompletedTask);
                break;
            case StopRun stop when _sessions.TryGetValue(stop.Session, out var stopped):
                await stopped.Session.StopAsync(stop.Force).ConfigureAwait(false);
                break;
            case LoadTestDetails load when _sessions.TryGetValue(load.Session, out var loaded):
                await loaded.Session.LoadDetailsAsync(load.Test, _shutdown.Token).ConfigureAwait(false);
                break;
            case CloseSession close when _sessions.Remove(close.Session, out var closed):
                await closed.Session.DisposeAsync().ConfigureAwait(false);
                await _events.PublishAsync(new SessionClosed(close.Session), _shutdown.Token).ConfigureAwait(false);
                break;
        }
    }

    private async Task LaunchAsync(Launch launch, SessionEntry entry, CancellationToken cancellationToken)
    {
        LaunchPlan plan;

        try
        {
            plan = _argumentParser.Parse(launch.WorkingDirectory, launch.Arguments);
        }
        catch (ArgumentException exception)
        {
            await _events.WriteAsync(LogSeverity.Error, "Arguments", exception.Message, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (await _workspace.LaunchAsync(plan, cancellationToken).ConfigureAwait(false) is { } selection)
        {
            await RunAsync(entry, new RunRequest(selection, ApplyFilters: true, UntilFailure: false), cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ImportAsync(string path, SessionEntry entry, CancellationToken cancellationToken)
    {
        if (SessionFile.IsSessionFile(path))
        {
            await RestoreAsync(path, entry, cancellationToken).ConfigureAwait(false);
            return;
        }

        IReadOnlyList<ImportedModule> modules;

        try
        {
            modules = await TrxReader.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            await _events.WriteAsync(LogSeverity.Error, Path.GetFileName(path), exception.Message, cancellationToken).ConfigureAwait(false);
            return;
        }

        await _workspace.AddResultsAsync(path, [.. modules.Select(imported => (imported.Module, (IReadOnlyList<TestDescriptor>)[.. imported.Results.Select(result => result.Test)]))], cancellationToken).ConfigureAwait(false);
        await entry.Session.ImportAsync([.. modules.SelectMany(imported => imported.Results)], cancellationToken).ConfigureAwait(false);
    }

    private async Task RestoreAsync(string path, SessionEntry entry, CancellationToken cancellationToken)
    {
        SessionFile file;

        try
        {
            file = await SessionFile.ReadAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            await _events.WriteAsync(LogSeverity.Error, Path.GetFileName(path), exception.Message, cancellationToken).ConfigureAwait(false);
            return;
        }

        entry.Options = file.Options;
        await _events.PublishAsync(new SessionRestored(entry.Session.Id, file.Name, file.Options), cancellationToken).ConfigureAwait(false);
        await _workspace.OpenAsync(file.Sources, cancellationToken).ConfigureAwait(false);
        await entry.Session.ImportAsync(file.Results, cancellationToken).ConfigureAwait(false);
    }

    private async Task RunAsync(SessionEntry entry, RunRequest request, CancellationToken cancellationToken)
    {
        // Repeating means once more, not until a failure again.
        entry.LastRun = request with { UntilFailure = false };
        var work = await _workspace.ResolveAsync(request.Selection, entry.Options, cancellationToken).ConfigureAwait(false);

        if (work.Count > 0)
        {
            await entry.Session.StartAsync(new RunPlan(work, request.ApplyFilters, request.UntilFailure), cancellationToken).ConfigureAwait(false);
        }
    }

    private SessionEntry GetSession(SessionId id)
    {
        if (!_sessions.TryGetValue(id, out var entry))
        {
            _sessions[id] = entry = new SessionEntry(new Session(id, _backends, _events, _timeProvider, _shutdown.Token));
        }

        return entry;
    }

    private sealed record RunRequest(TestSelection Selection, bool ApplyFilters, bool UntilFailure);

    private sealed class SessionEntry(Session session)
    {
        public Session Session { get; } = session;

        private volatile SessionOptions _options = SessionOptions.Default;

        /// <summary>Only used by the jobs of the workspace.</summary>
        public RunRequest? LastRun { get; set; }

        /// <summary>Set by the command loop, read by the jobs of the workspace.</summary>
        public SessionOptions Options
        {
            get => _options;
            set => _options = value;
        }
    }
}

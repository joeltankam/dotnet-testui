using System.Threading.Channels;

using TestUI.Contracts;

namespace TestUI.Engine.Workspaces;

/// <summary>
/// The opened sources, their modules and tests. Jobs run one after the other on a single loop, which is the only
/// code that touches the state.
/// </summary>
internal sealed class Workspace : IAsyncDisposable
{
    private readonly Channel<(Func<CancellationToken, Task> Job, CancellationToken Canceled)> _jobs =
        Channel.CreateUnbounded<(Func<CancellationToken, Task>, CancellationToken)>(new UnboundedChannelOptions { SingleReader = true });

    private readonly IProjectTools _projectTools;
    private readonly BackendSelector _backends;
    private readonly EventStream _events;
    private readonly CancellationToken _shutdown;
    private readonly Dictionary<string, TestOptions> _sources = new(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<ModuleKey, ModuleEntry> _modules = [];
    private readonly HashSet<string> _resultFiles = new(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
    private readonly Task _loop;
    private CancellationTokenSource _activity = new();
    private WorkspaceActivity _currentActivity;

    public Workspace(IProjectTools projectTools, BackendSelector backends, EventStream events, CancellationToken shutdown)
    {
        _projectTools = projectTools;
        _backends = backends;
        _events = events;
        _shutdown = shutdown;
        _loop = Task.Run(ProcessAsync, CancellationToken.None);
    }

    /// <summary>Queues a job. Only the engine's command loop may call it.</summary>
    public void Enqueue(Func<CancellationToken, Task> job)
    {
        _jobs.Writer.TryWrite((job, _activity.Token));
    }

    /// <summary>Cancels the current job and the queued ones. Only the engine's command loop may call it.</summary>
    public async Task CancelActivityAsync()
    {
        var canceled = _activity;
        _activity = new CancellationTokenSource();
        await canceled.CancelAsync().ConfigureAwait(false);
    }

    /// <summary>Opens the sources of a command line and builds them if asked. Other sources are not touched.</summary>
    /// <returns>The tests to run, or null when there is nothing to run.</returns>
    public async Task<TestSelection?> LaunchAsync(LaunchPlan plan, CancellationToken cancellationToken)
    {
        foreach (var source in plan.Sources)
        {
            _sources[Path.GetFullPath(source)] = plan.Options;
        }

        var sources = plan.Sources.Select(Path.GetFullPath).ToList();
        var isBuilt = !plan.Options.Build || await BuildAsync(sources, cancellationToken).ConfigureAwait(false);
        var modules = await LoadModulesAsync(sources, cancellationToken).ConfigureAwait(false);
        await DiscoverAsync(modules, cancellationToken).ConfigureAwait(false);

        return isBuilt && !plan.Options.DiscoverOnly && modules.Count > 0 ? new TestSelection([.. modules.Select(entry => entry.Module.Key)], []) : null;
    }

    /// <summary>The opened solutions, projects and assemblies. Only used by the jobs of the workspace.</summary>
    public IReadOnlyList<string> SourcePaths => [.. _sources.Keys];

    public async Task OpenAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        var added = paths.Select(Path.GetFullPath).Where(path => _sources.TryAdd(path, TestOptions.Default)).ToList();
        var modules = await LoadModulesAsync(added, cancellationToken).ConfigureAwait(false);
        await DiscoverAsync(modules, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Shows the tests of a results file. They only exist in the file, so they are never built, refreshed or run.</summary>
    public async Task AddResultsAsync(string path, IReadOnlyList<(TestModule Module, IReadOnlyList<TestDescriptor> Tests)> modules, CancellationToken cancellationToken)
    {
        _resultFiles.Add(path);

        foreach (var (module, tests) in modules)
        {
            _modules[module.Key] = new ModuleEntry(path, module) { State = ModuleState.Ready, Tests = tests };
        }

        await PublishAsync(cancellationToken).ConfigureAwait(false);

        foreach (var (module, tests) in modules)
        {
            await _events.PublishAsync(new TestsDiscovered(module.Key, tests), cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task CloseAsync(CancellationToken cancellationToken)
    {
        _sources.Clear();
        _resultFiles.Clear();
        _modules.Clear();
        await PublishAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await LoadModulesAsync([.. _sources.Keys], cancellationToken).ConfigureAwait(false);
        await DiscoverAsync([.. _modules.Values], cancellationToken).ConfigureAwait(false);
    }

    public async Task BuildAndRefreshAsync(CancellationToken cancellationToken)
    {
        await BuildAsync([.. _sources.Keys], cancellationToken).ConfigureAwait(false);
        await RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Turns a selection into the work of each module, with the options of a session.</summary>
    public async Task<IReadOnlyList<ModuleWork>> ResolveAsync(TestSelection selection, SessionOptions session, CancellationToken cancellationToken)
    {
        var tests = selection.Tests.ToLookup(test => test.Module);
        var whole = selection.Modules.ToHashSet();
        var selected = _modules.Values
            .Where(entry => (selection.IsAll || whole.Contains(entry.Module.Key) || tests.Contains(entry.Module.Key)) && _sources.ContainsKey(entry.Source))
            .Where(entry => session.TargetFramework is null || string.Equals(entry.Module.TargetFramework, session.TargetFramework, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var sources = selected.Select(entry => entry.Source).Distinct().ToList();

        if (session.BuildBeforeRun && !await BuildAsync(sources, session, cancellationToken).ConfigureAwait(false))
        {
            return [];
        }

        var configured = session.Configuration is null ? null : await FindConfiguredModulesAsync(sources, session, cancellationToken).ConfigureAwait(false);
        var work = new List<ModuleWork>();
        var isChanged = false;

        foreach (var entry in selected)
        {
            var key = entry.Module.Key;
            var options = WithSession(_sources[entry.Source], session);

            // The tree knows the module by its key, so the module of the configuration keeps it.
            var module = configured is null ? entry.Module : configured.GetValueOrDefault((entry.Module.ProjectPath, entry.Module.TargetFramework)) is { } found ? found with { Key = key } : null;

            if (module is null || !File.Exists(module.AssemblyPath))
            {
                var message = session.Configuration is null ? "Not built. Build it to run its tests." : $"Not built in {session.Configuration}. Build it to run its tests.";
                await _events.WriteAsync(LogSeverity.Warning, entry.Module.Name, message, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var isOutOfDate = BuildFreshness.IsOutOfDate(module);

            // The tree shows the state of the configuration of the sources.
            if (configured is null && isOutOfDate != entry.IsOutOfDate)
            {
                entry.IsOutOfDate = isOutOfDate;
                isChanged = true;
            }

            if (isOutOfDate)
            {
                await _events.WriteAsync(LogSeverity.Warning, entry.Module.Name, "Its sources changed after the last build. The run uses the last build.", cancellationToken).ConfigureAwait(false);
            }

            if (selection.IsAll || whole.Contains(key))
            {
                work.Add(new ModuleWork(module, options, entry.Tests, IsWholeModule: true));
                continue;
            }

            // A test can be missing here when it was first seen in a run. Its id is enough to run it.
            var known = entry.Tests.ToDictionary(test => test.Key);
            var chosen = tests[key].Distinct().Select(test => known.GetValueOrDefault(test) ?? new TestDescriptor(test, test.Uid));
            work.Add(new ModuleWork(module, options, [.. chosen], IsWholeModule: false));
        }

        if (isChanged)
        {
            await PublishAsync(cancellationToken).ConfigureAwait(false);
        }

        return work;
    }

    public async ValueTask DisposeAsync()
    {
        _jobs.Writer.TryComplete();
        await _activity.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);
        _activity.Dispose();
    }

    private async Task ProcessAsync()
    {
        try
        {
            await ProcessJobsAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
        }
    }

    private async Task ProcessJobsAsync()
    {
        await foreach (var (job, canceled) in _jobs.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(canceled, _shutdown);

            try
            {
                linked.Token.ThrowIfCancellationRequested();
                await job(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (linked.IsCancellationRequested)
            {
                ResetDiscoveringModules();
            }
            catch (Exception exception) when (!_shutdown.IsCancellationRequested)
            {
                // A failed job must not end the loop: the user can correct the cause and try again.
                await _events.WriteAsync(LogSeverity.Error, "Workspace", exception.Message, _shutdown).ConfigureAwait(false);
            }

            if (_shutdown.IsCancellationRequested)
            {
                return;
            }

            await SetActivityAsync(WorkspaceActivity.Idle, _shutdown).ConfigureAwait(false);
        }
    }

    private Task<bool> BuildAsync(IReadOnlyList<string> sources, CancellationToken cancellationToken)
    {
        return BuildAsync(sources, SessionOptions.Default, cancellationToken);
    }

    private async Task<bool> BuildAsync(IReadOnlyList<string> sources, SessionOptions session, CancellationToken cancellationToken)
    {
        await SetActivityAsync(WorkspaceActivity.Building, cancellationToken).ConfigureAwait(false);
        var succeeded = true;

        foreach (var source in sources)
        {
            succeeded &= await _projectTools.BuildAsync(source, WithSession(_sources[source], session), _events, cancellationToken).ConfigureAwait(false);
        }

        return succeeded;
    }

    /// <summary>Finds where the modules of the sources are built in the configuration of a session.</summary>
    private async Task<Dictionary<(string?, string?), TestModule>> FindConfiguredModulesAsync(IReadOnlyList<string> sources, SessionOptions session, CancellationToken cancellationToken)
    {
        var modules = new Dictionary<(string?, string?), TestModule>();

        foreach (var source in sources)
        {
            try
            {
                await foreach (var module in _projectTools.FindModulesAsync(source, WithSession(_sources[source], session), cancellationToken).ConfigureAwait(false))
                {
                    modules[(module.ProjectPath, module.TargetFramework)] = module;
                }
            }
            catch (ProjectToolsException exception)
            {
                await _events.WriteAsync(LogSeverity.Error, Path.GetFileName(source), exception.Message, cancellationToken).ConfigureAwait(false);
            }
        }

        return modules;
    }

    /// <summary>The options of a source, changed by those of a session.</summary>
    internal static TestOptions WithSession(TestOptions options, SessionOptions session)
    {
        if (session.Configuration is not { } configuration)
        {
            return options;
        }

        var arguments = new List<string>();

        for (var index = 0; index < options.BuildArguments.Count; index++)
        {
            if (options.BuildArguments[index] is "-c" or "--configuration")
            {
                index++;
                continue;
            }

            arguments.Add(options.BuildArguments[index]);
        }

        arguments.AddRange(["--configuration", configuration]);

        return options with
        {
            BuildArguments = arguments,
            ProjectProperties = new Dictionary<string, string>(options.ProjectProperties) { ["Configuration"] = configuration },
        };
    }

    private async Task<List<ModuleEntry>> LoadModulesAsync(IReadOnlyList<string> sources, CancellationToken cancellationToken)
    {
        await SetActivityAsync(WorkspaceActivity.Loading, cancellationToken).ConfigureAwait(false);
        var loaded = new List<ModuleEntry>();

        foreach (var source in sources)
        {
            var found = new HashSet<ModuleKey>();

            try
            {
                await foreach (var module in _projectTools.FindModulesAsync(source, _sources[source], cancellationToken).ConfigureAwait(false))
                {
                    found.Add(module.Key);
                    var known = _modules.GetValueOrDefault(module.Key);
                    var entry = new ModuleEntry(source, module)
                    {
                        State = File.Exists(module.AssemblyPath) ? ModuleState.Discovering : ModuleState.NotBuilt,
                        IsOutOfDate = BuildFreshness.IsOutOfDate(module),
                        Tests = known?.Tests ?? [],
                    };
                    _modules[module.Key] = entry;
                    loaded.Add(entry);
                    await PublishAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            catch (ProjectToolsException exception)
            {
                await _events.WriteAsync(LogSeverity.Error, Path.GetFileName(source), exception.Message, cancellationToken).ConfigureAwait(false);
                continue;
            }

            foreach (var (key, entry) in _modules)
            {
                if (entry.Source == source && !found.Contains(key))
                {
                    _modules.Remove(key);
                }
            }

            if (found.Count == 0)
            {
                await _events.WriteAsync(LogSeverity.Warning, Path.GetFileName(source), "No test project was found.", cancellationToken).ConfigureAwait(false);
            }
        }

        return loaded;
    }

    private async Task DiscoverAsync(IReadOnlyList<ModuleEntry> modules, CancellationToken cancellationToken)
    {
        await SetActivityAsync(WorkspaceActivity.Discovering, cancellationToken).ConfigureAwait(false);
        using var limit = new SemaphoreSlim(Math.Max(1, Environment.ProcessorCount / 2));
        var discoveries = modules
            .Where(entry => entry.State is ModuleState.Discovering)
            .Select(entry => DiscoverModuleAsync(entry, limit, cancellationToken))
            .ToList();

        // Discoveries run in parallel, but their results are applied here, one at a time.
        await foreach (var discovery in Task.WhenEach(discoveries).ConfigureAwait(false))
        {
            var (entry, tests, error) = await discovery.ConfigureAwait(false);
            entry.State = error is null ? ModuleState.Ready : ModuleState.Failed;
            entry.Message = error;
            entry.Tests = tests;
            await _events.PublishAsync(new TestsDiscovered(entry.Module.Key, tests), cancellationToken).ConfigureAwait(false);
            await PublishAsync(cancellationToken).ConfigureAwait(false);

            if (error is not null)
            {
                await _events.WriteAsync(LogSeverity.Error, entry.Module.Name, error, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<(ModuleEntry Entry, IReadOnlyList<TestDescriptor> Tests, string? Error)> DiscoverModuleAsync(
        ModuleEntry entry,
        SemaphoreSlim limit,
        CancellationToken cancellationToken)
    {
        await limit.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var sink = new DiscoverySink(entry.Module, _events);
            var options = _sources[entry.Source];
            await _backends.InvokeAsync(
                entry.Module,
                options,
                backend => backend.DiscoverAsync(entry.Module, options, sink, cancellationToken),
                cancellationToken).ConfigureAwait(false);

            return (entry, sink.Tests, null);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Whatever a backend throws, the other modules must continue.
            return (entry, [], exception.Message);
        }
        finally
        {
            limit.Release();
        }
    }

    private void ResetDiscoveringModules()
    {
        foreach (var entry in _modules.Values.Where(entry => entry.State is ModuleState.Discovering))
        {
            entry.State = entry.Tests.Count > 0 ? ModuleState.Ready : ModuleState.Failed;
            entry.Message = "Canceled.";
        }
    }

    private async ValueTask SetActivityAsync(WorkspaceActivity activity, CancellationToken cancellationToken)
    {
        _currentActivity = activity;
        await PublishAsync(cancellationToken).ConfigureAwait(false);
    }

    private ValueTask PublishAsync(CancellationToken cancellationToken)
    {
        var modules = _modules.Values.Select(entry => new ModuleSnapshot(entry.Module, entry.State, entry.Message, entry.IsOutOfDate)).ToList();

        return _events.PublishAsync(new WorkspaceChanged([.. _sources.Keys, .. _resultFiles], modules, _currentActivity), cancellationToken);
    }

    private sealed class ModuleEntry(string source, TestModule module)
    {
        public string Source { get; } = source;

        public TestModule Module { get; } = module;

        public ModuleState State { get; set; }

        public string? Message { get; set; }

        public bool IsOutOfDate { get; set; }

        public IReadOnlyList<TestDescriptor> Tests { get; set; } = [];
    }

    private sealed class DiscoverySink(TestModule module, EventStream events) : IBackendSink
    {
        private readonly Dictionary<TestKey, TestDescriptor> _tests = [];

        public IReadOnlyList<TestDescriptor> Tests => [.. _tests.Values];

        public ValueTask ReportAsync(BackendEvent backendEvent, CancellationToken cancellationToken)
        {
            switch (backendEvent)
            {
                case TestReported reported:
                    _tests[reported.Details.Test.Key] = reported.Details.Test;
                    return ValueTask.CompletedTask;
                case BackendMessage message:
                    return events.WriteAsync(message.Severity, module.Name, message.Text, cancellationToken);
                default:
                    return ValueTask.CompletedTask;
            }
        }
    }
}

/// <summary>Tests of one module to run.</summary>
/// <param name="Module">The module.</param>
/// <param name="Options">Options of its source.</param>
/// <param name="Tests">The tests expected to run, as far as they are known.</param>
/// <param name="IsWholeModule">Whether every test of the module runs, including unknown ones.</param>
internal sealed record ModuleWork(TestModule Module, TestOptions Options, IReadOnlyList<TestDescriptor> Tests, bool IsWholeModule);

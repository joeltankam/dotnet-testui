using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using TestUI.Contracts;
using TestUI.Presentation.Tree;

namespace TestUI.Presentation;

/// <summary>The main window. All members must be used from the user interface thread.</summary>
public sealed class MainViewModel : ObservableObject, IAsyncDisposable
{
    private const int MaxLogEntries = 1000;
    private const int MaxEventsPerUpdate = 64;

    private static readonly Uri _repository = new("https://github.com/joeltankam/dotnet-testui");
    private static readonly string[] _supportedExtensions = [".sln", ".slnx", ".csproj", ".fsproj", ".vbproj", ".dll", ".exe"];

    private readonly IEngineConnection _engine;
    private readonly IUserInterface _userInterface;
    private readonly TimeProvider _timeProvider;
    private readonly SessionId _session = SessionId.New();
    private readonly CancellationTokenSource _closing = new();
    private readonly Task _pump;
    private WorkspaceActivity _activity;
    private int _sourceCount;
    private long _runStartedAt;
    private TimeSpan _elapsed;
    private bool _hasRun;
    private bool _isRunning;
    private bool _isStopping;
    private bool _isLogVisible;
    private bool _showLabels = true;
    private int _errorCount;
    private int _runTotal;
    private string _backend = string.Empty;
    private string _searchText = string.Empty;
    private TestNode? _selectedNode;

    /// <summary>Creates the view model and starts to listen to the engine.</summary>
    public MainViewModel(IEngineConnection engine, IUserInterface userInterface, TimeProvider timeProvider)
    {
        _engine = engine;
        _userInterface = userInterface;
        _timeProvider = timeProvider;

        Open = Create(Strings.ActionOpen, ActionIcon.Open, "Ctrl+O", OpenAsync);
        Build = Create(Strings.ActionBuild, ActionIcon.Build, "Ctrl+B", () => SendAsync(new BuildSources()), () => IsIdle && _sourceCount > 0);
        Refresh = Create(Strings.ActionRefresh, ActionIcon.Refresh, "F5", () => SendAsync(new RefreshTests()), () => IsIdle && _sourceCount > 0);
        RunAll = Create(Strings.ActionRunAll, ActionIcon.RunAll, "Ctrl+Shift+R", () => SendAsync(new StartRun(_session, TestSelection.All)), () => IsIdle && Tree.TestCount > 0);
        RunSelected = Create(Strings.ActionRunSelected, ActionIcon.Run, "Ctrl+R", RunSelectedAsync, () => IsIdle && SelectedNode is { TestCount: > 0 });
        Repeat = Create(Strings.ActionRepeat, ActionIcon.Repeat, "Ctrl+T", () => SendAsync(new RepeatRun(_session)), () => IsIdle && _hasRun);
        Stop = Create(Strings.ActionStop, ActionIcon.Stop, "Ctrl+.", StopAsync, () => IsBusy);
        ExpandAll = Create(Strings.ActionExpandAll, () => ChangeTree(() => Tree.SetAllExpanded(true)));
        CollapseAll = Create(Strings.ActionCollapseAll, () => ChangeTree(() => Tree.SetAllExpanded(false)));
        ToggleLog = new UserAction(Strings.ActionLog, ActionIcon.Log, "Ctrl+L", new RelayCommand(() => IsLogVisible = !IsLogVisible));
        Exit = Create(Strings.ActionExit, userInterface.Close);
        Documentation = Create(Strings.ActionDocumentation, ActionIcon.None, string.Empty, () => userInterface.OpenUriAsync(_repository));
        ReportProblem = Create(Strings.ActionReportProblem, ActionIcon.None, string.Empty, () => userInterface.OpenUriAsync(new Uri(_repository, "dotnet-testui/issues")));
        About = Create(Strings.ActionAbout, ActionIcon.None, string.Empty, userInterface.ShowAboutAsync);
        Counters =
        [
            .. new[] { TestStatus.Passed, TestStatus.Failed, TestStatus.Skipped, TestStatus.Aborted, TestStatus.Inconclusive, TestStatus.NotRun }
                .Select(status => new StatusCounter(status, ApplyFilter)),
        ];

        _pump = Task.Run(PumpAsync);
    }

    /// <summary>The test tree.</summary>
    public TestTree Tree { get; } = new();

    /// <summary>Details of the selected row.</summary>
    public DetailsViewModel Details { get; } = new();

    /// <summary>Counters of the tests by status.</summary>
    public IReadOnlyList<StatusCounter> Counters { get; }

    /// <summary>The execution log, oldest entry first.</summary>
    public ObservableCollection<LogWritten> Log { get; } = [];

    /// <summary>Opens files.</summary>
    public UserAction Open { get; }

    /// <summary>Builds the opened sources.</summary>
    public UserAction Build { get; }

    /// <summary>Finds the tests again.</summary>
    public UserAction Refresh { get; }

    /// <summary>Runs every test.</summary>
    public UserAction RunAll { get; }

    /// <summary>Runs the tests of the selected row.</summary>
    public UserAction RunSelected { get; }

    /// <summary>Repeats the last run.</summary>
    public UserAction Repeat { get; }

    /// <summary>Stops what is in progress. During a stop, it becomes a force stop.</summary>
    public UserAction Stop { get; }

    /// <summary>Expands the tree.</summary>
    public UserAction ExpandAll { get; }

    /// <summary>Collapses the tree.</summary>
    public UserAction CollapseAll { get; }

    /// <summary>Shows or hides the log.</summary>
    public UserAction ToggleLog { get; }

    /// <summary>Closes the window.</summary>
    public UserAction Exit { get; }

    /// <summary>Opens the documentation.</summary>
    public UserAction Documentation { get; }

    /// <summary>Opens the list of issues.</summary>
    public UserAction ReportProblem { get; }

    /// <summary>Shows the version.</summary>
    public UserAction About { get; }

    /// <summary>The selected row.</summary>
    public TestNode? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (SetProperty(ref _selectedNode, value))
            {
                Details.Show(value);
                RequestDetails();
                RunSelected.Command.NotifyCanExecuteChanged();
            }
        }
    }

    /// <summary>Text that visible tests contain.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>Whether nothing was opened yet.</summary>
    public bool IsEmpty => _sourceCount == 0 && _activity is WorkspaceActivity.Idle;

    /// <summary>Whether tests are running.</summary>
    public bool IsRunning => _isRunning;

    /// <summary>Whether something is in progress whose end is unknown.</summary>
    public bool IsIndeterminate => _activity is not WorkspaceActivity.Idle;

    /// <summary>Finished part of the run, from 0 to 100.</summary>
    public double Progress { get; private set; }

    /// <summary>Whether a test failed in the current results.</summary>
    public bool HasFailures { get; private set; }

    /// <summary>Total number of tests.</summary>
    public string TotalText => string.Format(CultureInfo.CurrentCulture, Strings.TotalTests, Tree.TestCount);

    /// <summary>Duration of the run.</summary>
    public string ElapsedText => _hasRun ? DurationFormat.Format(_elapsed) : string.Empty;

    /// <summary>What the application is doing.</summary>
    public string StatusMessage => _activity switch
    {
        WorkspaceActivity.Loading => Strings.ActivityLoading,
        WorkspaceActivity.Building => Strings.ActivityBuilding,
        WorkspaceActivity.Discovering => Strings.ActivityDiscovering,
        _ when _isStopping => Strings.ActivityStopping,
        _ when _isRunning => Strings.ActivityRunning,
        _ => Strings.ActivityIdle,
    };

    /// <summary>Backend of the last run.</summary>
    public string Backend => _backend;

    /// <summary>State of the log, such as the number of errors.</summary>
    public string LogSummary => _errorCount == 0 ? Strings.ActionLog : string.Format(CultureInfo.CurrentCulture, Strings.LogErrors, _errorCount);

    /// <summary>Whether the log is shown.</summary>
    public bool IsLogVisible
    {
        get => _isLogVisible;
        set => SetProperty(ref _isLogVisible, value);
    }

    /// <summary>Whether the toolbar has room for texts next to its icons. Set by the view.</summary>
    public bool ShowLabels
    {
        get => _showLabels;
        set => SetProperty(ref _showLabels, value);
    }

    private bool IsIdle => !_isRunning && _activity is WorkspaceActivity.Idle;

    private bool IsBusy => !IsIdle;

    /// <summary>Opens and runs tests as <c>dotnet test</c> would.</summary>
    public Task LaunchAsync(string workingDirectory, IReadOnlyList<string> arguments)
    {
        return SendAsync(new Launch(_session, workingDirectory, arguments));
    }

    /// <summary>Opens files, for example after a drop. Unsupported files are reported in the log.</summary>
    public async Task OpenFilesAsync(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var supported = paths.Where(IsSupported).ToList();

        foreach (var path in paths.Except(supported))
        {
            AddLog(new LogWritten(
                _timeProvider.GetLocalNow(),
                LogSeverity.Error,
                Path.GetFileName(path),
                string.Format(CultureInfo.CurrentCulture, Strings.UnsupportedFile, string.Join(", ", _supportedExtensions))));
        }

        if (supported.Count > 0)
        {
            await SendAsync(new OpenSources(supported)).ConfigureAwait(true);
        }
    }

    /// <summary>Shows or hides the children of a row.</summary>
    public void SetExpanded(TestNode node, bool isExpanded)
    {
        ChangeTree(() => Tree.SetExpanded(node, isExpanded));
    }

    /// <summary>Whether a file can be opened.</summary>
    public static bool IsSupported(string path)
    {
        return _supportedExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Extensions of the files that can be opened, with their dot.</summary>
    public static IReadOnlyList<string> SupportedExtensions => _supportedExtensions;

    /// <summary>Stops everything.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_closing.IsCancellationRequested)
        {
            return;
        }

        await _closing.CancelAsync().ConfigureAwait(false);
        await _engine.DisposeAsync().ConfigureAwait(false);
        await _pump.ConfigureAwait(false);
        _closing.Dispose();
    }

    private static UserAction Create(string label, ActionIcon icon, string shortcut, Func<Task> execute, Func<bool>? canExecute = null)
    {
        return new UserAction(label, icon, shortcut, new AsyncRelayCommand(execute, canExecute ?? (static () => true)));
    }

    private static UserAction Create(string label, Action execute)
    {
        return new UserAction(label, ActionIcon.None, string.Empty, new RelayCommand(execute));
    }

    private async Task SendAsync(EngineCommand command)
    {
        try
        {
            await _engine.SendAsync(command).ConfigureAwait(true);
        }
        catch (ObjectDisposedException)
        {
            // The window is closing.
        }
    }

    private async Task OpenAsync()
    {
        await OpenFilesAsync(await _userInterface.PickFilesAsync().ConfigureAwait(true)).ConfigureAwait(true);
    }

    private Task RunSelectedAsync()
    {
        if (SelectedNode is not { } node)
        {
            return Task.CompletedTask;
        }

        var tests = node.GetTests().Select(test => test.Key).ToList();
        var selection = node.Kind is TestNodeKind.Module ? new TestSelection([tests[0].Module], []) : new TestSelection([], tests);

        return SendAsync(new StartRun(_session, selection));
    }

    private async Task StopAsync()
    {
        if (_activity is not WorkspaceActivity.Idle)
        {
            await SendAsync(new CancelWorkspaceActivity()).ConfigureAwait(true);
        }

        if (_isRunning)
        {
            var force = _isStopping;
            _isStopping = true;
            NotifyActivity();
            await SendAsync(new StopRun(_session, force)).ConfigureAwait(true);
        }
    }

    private void ApplyFilter()
    {
        ChangeTree(() => Tree.SetFilter(SearchText, [.. Counters.Where(counter => counter.IsActive).Select(counter => counter.Status)]));
    }

    private void RequestDetails()
    {
        if (SelectedNode is { Test: { } test, Status: not (TestStatus.NotRun or TestStatus.Pending or TestStatus.Running) })
        {
            _ = SendAsync(new LoadTestDetails(_session, test.Key));
        }
    }

    /// <summary>
    /// Runs an action on the user interface thread, but does not wait for that thread once the window is closing: it may
    /// be waiting for this view model.
    /// </summary>
    private Task InvokeAsync(Action action)
    {
        return _userInterface.InvokeAsync(action).WaitAsync(_closing.Token);
    }

    /// <summary>Moves events from the engine to the user interface thread, several at a time.</summary>
    private async Task PumpAsync()
    {
        var ticker = TickAsync();

        try
        {
            while (await _engine.Events.WaitToReadAsync(_closing.Token).ConfigureAwait(false))
            {
                var batch = new List<EngineEvent>();

                while (batch.Count < MaxEventsPerUpdate && _engine.Events.TryRead(out var engineEvent))
                {
                    batch.Add(engineEvent);
                }

                await InvokeAsync(() => batch.ForEach(Handle)).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }

        await ticker.ConfigureAwait(false);
    }

    private async Task TickAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200), _timeProvider);

        try
        {
            while (await timer.WaitForNextTickAsync(_closing.Token).ConfigureAwait(false))
            {
                if (Volatile.Read(ref _isRunning))
                {
                    await InvokeAsync(UpdateElapsed).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
    }

    private void Handle(EngineEvent engineEvent)
    {
        switch (engineEvent)
        {
            case WorkspaceChanged changed:
                _activity = changed.Activity;
                _sourceCount = changed.Sources.Count;
                ChangeTree(() => Tree.SetModules(changed.Modules));
                NotifyActivity();
                break;
            case TestsDiscovered discovered:
                ChangeTree(() => Tree.SetTests(discovered.Module, discovered.Tests));
                UpdateCounters();
                break;
            case RunStarted started when started.Session == _session:
                _runStartedAt = _timeProvider.GetTimestamp();
                _hasRun = true;
                _runTotal = 0;
                SetRunning(true);
                UpdateElapsed();
                break;
            case ModuleRunStarted started when started.Session == _session:
                _backend = started.Backend;
                OnPropertyChanged(nameof(Backend));
                break;
            case TestsUpdated updated when updated.Session == _session:
                Apply(updated.Updates);
                break;
            case RunFinished finished when finished.Session == _session:
                _elapsed = finished.Duration;
                SetRunning(false);
                UpdateCounters();
                OnPropertyChanged(nameof(ElapsedText));
                break;
            case TestDetailsLoaded loaded when loaded.Session == _session:
                Details.SetDetails(loaded.Details);
                break;
            case LogWritten written:
                AddLog(written);
                break;
        }
    }

    private void Apply(IReadOnlyList<TestUpdate> updates)
    {
        ChangeTree(() => Tree.Apply(updates));
        UpdateCounters();
        Details.Refresh();

        if (SelectedNode?.Test is { } selected && updates.Any(update => update.Test == selected.Key))
        {
            Details.Show(SelectedNode);
            RequestDetails();
        }
    }

    /// <summary>
    /// Changes the tree and keeps the selection. A list forgets it when many rows change, a row can be replaced by
    /// another for the same test, and a hidden row gives its place to the closest visible group.
    /// </summary>
    private void ChangeTree(Action change)
    {
        var selected = SelectedNode;
        change();

        for (selected = selected is null ? null : Tree.FindReplacement(selected); selected is { IsVisible: false }; selected = selected.Parent)
        {
        }

        SelectedNode = selected;
    }

    private void SetRunning(bool isRunning)
    {
        Volatile.Write(ref _isRunning, isRunning);
        _isStopping = false;
        NotifyActivity();
    }

    private void UpdateElapsed()
    {
        if (_isRunning)
        {
            _elapsed = _timeProvider.GetElapsedTime(_runStartedAt);
            OnPropertyChanged(nameof(ElapsedText));
        }
    }

    private void UpdateCounters()
    {
        foreach (var counter in Counters)
        {
            counter.Count = Tree.GetCount(counter.Status);
        }

        // The largest number of waiting tests seen in the run is its size.
        var waiting = Tree.GetCount(TestStatus.Pending) + Tree.GetCount(TestStatus.Running);
        _runTotal = Math.Max(_runTotal, waiting);
        Progress = !_hasRun ? 0 : _isRunning && _runTotal > 0 ? 100.0 * (_runTotal - waiting) / _runTotal : _isRunning ? 0 : 100;
        HasFailures = Tree.GetCount(TestStatus.Failed) + Tree.GetCount(TestStatus.Aborted) > 0;
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(HasFailures));
        OnPropertyChanged(nameof(TotalText));
        NotifyCommands();
    }

    private void NotifyActivity()
    {
        Stop.Label = _isStopping ? Strings.ActionForceStop : Strings.ActionStop;
        Stop.Icon = _isStopping ? ActionIcon.ForceStop : ActionIcon.Stop;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsIndeterminate));
        OnPropertyChanged(nameof(StatusMessage));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        foreach (var action in new[] { Build, Refresh, RunAll, RunSelected, Repeat, Stop })
        {
            action.Command.NotifyCanExecuteChanged();
        }
    }

    private void AddLog(LogWritten entry)
    {
        if (Log.Count == MaxLogEntries)
        {
            Log.RemoveAt(0);
        }

        Log.Add(entry);

        if (entry.Severity is LogSeverity.Error)
        {
            _errorCount++;
            IsLogVisible = true;
            OnPropertyChanged(nameof(LogSummary));
        }
    }
}

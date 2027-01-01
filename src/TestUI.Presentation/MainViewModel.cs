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
    private static readonly string[] _supportedExtensions = [".sln", ".slnx", ".slnf", ".csproj", ".fsproj", ".vbproj", ".dll", ".exe"];

    private readonly IEngineConnection _engine;
    private readonly IUserInterface _userInterface;
    private readonly ICodeEditorLauncher _editors;
    private readonly TimeProvider _timeProvider;
    private readonly AttachmentStore _attachments;
    private readonly SessionId _session = SessionId.New();
    private readonly CancellationTokenSource _closing = new();
    private readonly Task _pump;
    private WorkspaceActivity _activity;
    private IReadOnlyList<string> _sources = [];
    private int _iteration;
    private long _runStartedAt;
    private TimeSpan _elapsed;
    private bool _hasRun;
    private bool _isRunning;
    private bool _isStopping;
    private bool _isLogVisible;
    private bool _isSettingsOpen;
    private bool _showLabels = true;
    private int _errorCount;
    private int _runTotal;
    private string _backend = string.Empty;
    private string _searchText = string.Empty;
    private TestNode? _selectedNode;
    private IReadOnlyList<TestNode> _selectedNodes = [];

    /// <summary>Creates the view model and starts to listen to the engine.</summary>
    /// <param name="engine">Finds and runs the tests.</param>
    /// <param name="userInterface">The window.</param>
    /// <param name="settings">Preferences of the user.</param>
    /// <param name="editors">Opens source files.</param>
    /// <param name="timeProvider">Source of time.</param>
    public MainViewModel(IEngineConnection engine, IUserInterface userInterface, ISettingsStore settings, ICodeEditorLauncher editors, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(userInterface);

        _engine = engine;
        _userInterface = userInterface;
        _editors = editors;
        _timeProvider = timeProvider;
        Tree = new TestTree(timeProvider);
        Settings = new SettingsViewModel(settings, editors, userInterface.ApplyTheme, OpenRecentAsync);
        _attachments = new AttachmentStore(OpenFileAsync);
        Details = new DetailsViewModel(OpenSourceAsync, Select, _attachments.Get);
        Groupings =
        [
            new MenuOption(Strings.GroupByNamespace, () => SetLayout(TestGrouping.Namespace, Settings.Current.Sorting)),
            new MenuOption(Strings.GroupByClass, () => SetLayout(TestGrouping.Class, Settings.Current.Sorting)),
            new MenuOption(Strings.GroupByCategory, () => SetLayout(TestGrouping.Category, Settings.Current.Sorting)),
        ];
        Sortings =
        [
            new MenuOption(Strings.SortByName, () => SetLayout(Settings.Current.Grouping, TestSorting.Name)),
            new MenuOption(Strings.SortByDuration, () => SetLayout(Settings.Current.Grouping, TestSorting.Duration)),
        ];

        Open = Create(Strings.ActionOpen, ActionIcon.Open, "Ctrl+O", OpenAsync);
        Build = Create(Strings.ActionBuild, ActionIcon.Build, "Ctrl+B", () => SendAsync(new BuildSources()), () => IsIdle && _sources.Count > 0);
        Refresh = Create(Strings.ActionRefresh, ActionIcon.Refresh, "F5", () => SendAsync(new RefreshTests()), () => IsIdle && _sources.Count > 0);
        RunAll = Create(Strings.ActionRunAll, ActionIcon.RunAll, "Ctrl+Shift+R", RunAllAsync,
            () => IsIdle && Tree.TestCount > 0 && (!Tree.IsFiltered || Tree.Modules.Any(module => module.IsMatch)));
        RunSelected = Create(Strings.ActionRunSelected, ActionIcon.Run, "Ctrl+R", () => RunSelectedAsync(untilFailure: false), () => IsIdle && HasSelectedTests);
        RunFailed = Create(Strings.ActionRunFailed, ActionIcon.RunFailed, "Ctrl+Shift+F", RunFailedAsync, () => IsIdle && HasFailures);
        RunUntilFailure = Create(Strings.ActionRunUntilFailure, ActionIcon.RunUntilFailure, string.Empty, () => RunSelectedAsync(untilFailure: true), () => IsIdle && HasSelectedTests);
        Repeat = Create(Strings.ActionRepeat, ActionIcon.Repeat, "Ctrl+T", () => SendAsync(new RepeatRun(_session)), () => IsIdle && _hasRun);
        Stop = Create(Strings.ActionStop, ActionIcon.Stop, "Ctrl+.", StopAsync, () => IsBusy);
        NextFailure = new UserAction(Strings.ActionNextFailure, ActionIcon.None, "F8", new RelayCommand(() => SelectFailure(forward: true), () => HasFailures));
        PreviousFailure = new UserAction(Strings.ActionPreviousFailure, ActionIcon.None, "Shift+F8", new RelayCommand(() => SelectFailure(forward: false), () => HasFailures));
        OpenSource = Create(Strings.ActionOpenSource, ActionIcon.Code, "F12", () => Details.SourceLocation is { } location ? OpenSourceAsync(location) : Task.CompletedTask, () => Details.SourceLocation is not null);
        CopyName = Create(Strings.ActionCopyName, ActionIcon.Copy, string.Empty, () => userInterface.CopyAsync(string.Join(Environment.NewLine, _selectedNodes.Select(DetailsViewModel.GetFullName))), () => SelectedNode is not null);
        CopyDetails = Create(Strings.ActionCopyDetails, ActionIcon.Copy, "Ctrl+Shift+C", () => userInterface.CopyAsync(Details.GetText()), () => SelectedNode is not null);
        CloseAll = Create(Strings.ActionCloseAll, ActionIcon.None, "Ctrl+Shift+W", () => SendAsync(new CloseSources()), () => IsIdle && _sources.Count > 0);
        ClearRecentFiles = Create(Strings.ActionClearRecentFiles, Settings.ClearRecentFiles);
        ClearFilter = Create(Strings.ClearFilter, ResetFilter);
        OpenSettings = new UserAction(Strings.ActionSettings, ActionIcon.Settings, "Ctrl+,", new RelayCommand(() => IsSettingsOpen = true));
        CloseSettings = Create(Strings.SettingsBack, () => IsSettingsOpen = false);
        ExpandAll = Create(Strings.ActionExpandAll, () => ChangeTree(() => Tree.SetAllExpanded(true)));
        CollapseAll = Create(Strings.ActionCollapseAll, () => ChangeTree(() => Tree.SetAllExpanded(false)));
        ToggleLog = new UserAction(Strings.ActionLog, ActionIcon.Log, "Ctrl+L", new RelayCommand(() => IsLogVisible = !IsLogVisible));
        Exit = Create(Strings.ActionExit, userInterface.Close);
        Documentation = Create(Strings.ActionDocumentation, ActionIcon.None, string.Empty, () => userInterface.OpenUriAsync(_repository));
        ReportProblem = Create(Strings.ActionReportProblem, ActionIcon.None, string.Empty, () => userInterface.OpenUriAsync(new Uri(_repository, "dotnet-testui/issues")));
        About = Create(Strings.ActionAbout, () => IsSettingsOpen = true);
        Counters =
        [
            .. new[] { TestStatus.Passed, TestStatus.Failed, TestStatus.Skipped, TestStatus.Aborted, TestStatus.Inconclusive, TestStatus.NotRun }
                .Select(status => new StatusCounter(status, ApplyFilter)),
        ];

        ApplyLayout();
        _ = Settings.LoadEditorsAsync();
        _pump = Task.Run(PumpAsync);
    }

    /// <summary>The test tree.</summary>
    public TestTree Tree { get; }

    /// <summary>Details of the selected row.</summary>
    public DetailsViewModel Details { get; }

    /// <summary>Preferences and recent files.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>Choices of levels of the tree.</summary>
    public IReadOnlyList<MenuOption> Groupings { get; }

    /// <summary>Choices of order of the tree.</summary>
    public IReadOnlyList<MenuOption> Sortings { get; }

    /// <summary>Counters of the tests by status.</summary>
    public IReadOnlyList<StatusCounter> Counters { get; }

    /// <summary>The execution log, oldest entry first.</summary>
    public ObservableCollection<LogEntry> Log { get; } = [];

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

    /// <summary>Runs the tests whose last result is a failure.</summary>
    public UserAction RunFailed { get; }

    /// <summary>Runs the tests of the selected row until one fails.</summary>
    public UserAction RunUntilFailure { get; }

    /// <summary>Selects the next failed test.</summary>
    public UserAction NextFailure { get; }

    /// <summary>Selects the previous failed test.</summary>
    public UserAction PreviousFailure { get; }

    /// <summary>Opens the source of the selected test.</summary>
    public UserAction OpenSource { get; }

    /// <summary>Copies the full name of the selected row.</summary>
    public UserAction CopyName { get; }

    /// <summary>Copies everything about the selected row.</summary>
    public UserAction CopyDetails { get; }

    /// <summary>Closes every source.</summary>
    public UserAction CloseAll { get; }

    /// <summary>Forgets the recent files.</summary>
    public UserAction ClearRecentFiles { get; }

    /// <summary>Shows every test again.</summary>
    public UserAction ClearFilter { get; }

    /// <summary>Shows the settings page.</summary>
    public UserAction OpenSettings { get; }

    /// <summary>Goes back to the tests.</summary>
    public UserAction CloseSettings { get; }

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

    /// <summary>Shows the version, on the settings page.</summary>
    public UserAction About { get; }

    /// <summary>Every action, for the keyboard shortcuts.</summary>
    public IReadOnlyList<UserAction> Actions =>
    [
        Open, CloseAll, OpenSettings, Exit,
        ExpandAll, CollapseAll, NextFailure, PreviousFailure, ToggleLog,
        RunAll, RunSelected, RunFailed, RunUntilFailure, Repeat, Stop, Build, Refresh, OpenSource, CopyName, CopyDetails,
        Documentation, ReportProblem, About,
    ];

    /// <summary>The current row, whose details are shown.</summary>
    public TestNode? SelectedNode
    {
        get => _selectedNode;
        set
        {
            if (value is null ? _selectedNodes.Count > 0 : !_selectedNodes.Contains(value))
            {
                _selectedNodes = value is null ? [] : [value];
                OnPropertyChanged(nameof(SelectedNodes));
            }

            if (SetProperty(ref _selectedNode, value))
            {
                Details.Show(value);
                RequestDetails();
                NotifyCommands();
            }
        }
    }

    /// <summary>Every selected row. Running and copying the names act on all of them.</summary>
    public IReadOnlyList<TestNode> SelectedNodes => _selectedNodes;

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
    public bool IsEmpty => _sources.Count == 0 && _activity is WorkspaceActivity.Idle;

    /// <summary>Whether tests exist, but the filter hides all of them.</summary>
    public bool HasNoMatch => Tree.TestCount > 0 && Tree.Rows.Count == 0;

    /// <summary>Whether the settings page covers the tests.</summary>
    public bool IsSettingsOpen
    {
        get => _isSettingsOpen;
        set => SetProperty(ref _isSettingsOpen, value);
    }

    /// <summary>Name of the opened source.</summary>
    public string SourceTitle => _sources.Count switch
    {
        0 => string.Empty,
        1 => Path.GetFileName(_sources[0]),
        _ => string.Format(CultureInfo.CurrentCulture, Strings.SeveralSources, Path.GetFileName(_sources[0]), _sources.Count - 1),
    };

    /// <summary>Title of the window.</summary>
    public string WindowTitle => _sources.Count == 0 ? "TestUI" : string.Format(CultureInfo.CurrentCulture, Strings.WindowTitle, SourceTitle);

    /// <summary>Whether tests are running.</summary>
    public bool IsRunning => _isRunning;

    /// <summary>Whether something is in progress whose end is unknown.</summary>
    public bool IsIndeterminate => _activity is not WorkspaceActivity.Idle;

    /// <summary>Finished part of the run, from 0 to 100.</summary>
    public double Progress { get; private set; }

    /// <summary>Proportions of the results.</summary>
    public ResultSummary Results { get; private set; }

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
        _ when _isRunning && _iteration > 1 => string.Format(CultureInfo.CurrentCulture, Strings.ActivityRepeating, _iteration),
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

    /// <summary>Whether the toolbar has room for labels next to its icons.</summary>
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

    /// <summary>
    /// Takes the selection of the list. The last added row becomes the current one, and the current row stays when it is
    /// still selected.
    /// </summary>
    /// <param name="selected">Every selected row.</param>
    /// <param name="added">The rows that the change selected.</param>
    public void Select(IReadOnlyList<TestNode> selected, IReadOnlyList<TestNode> added)
    {
        _selectedNodes = selected;
        OnPropertyChanged(nameof(SelectedNodes));
        SelectedNode = added.Count > 0 ? added[^1]
            : SelectedNode is { } current && selected.Contains(current) ? current
            : selected.Count > 0 ? selected[0] : null;
        NotifyCommands();
    }

    /// <summary>Lists the ways to complete the last word of the search box.</summary>
    public IReadOnlyList<SearchSuggestion> GetSearchSuggestions(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return SearchSuggester.Suggest(text, Tree.Modules.SelectMany(node => node.GetTestNodes()));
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

    private Task OpenRecentAsync(string path)
    {
        if (File.Exists(path))
        {
            return OpenFilesAsync([path]);
        }

        AddLog(new LogWritten(_timeProvider.GetLocalNow(), LogSeverity.Error, Path.GetFileName(path), string.Format(CultureInfo.CurrentCulture, Strings.FileMissing, path)));

        return Task.CompletedTask;
    }

    private async Task OpenFileAsync(string path)
    {
        if (File.Exists(path))
        {
            await _userInterface.OpenFileAsync(path).ConfigureAwait(true);
        }
        else
        {
            AddLog(new LogWritten(_timeProvider.GetLocalNow(), LogSeverity.Warning, Path.GetFileName(path), Strings.AttachmentMissing));
        }
    }

    private async Task OpenSourceAsync(SourceLocation location)
    {
        if (Settings.EditorIndex < 0)
        {
            return;
        }

        try
        {
            await _editors.OpenAsync(Settings.Editors[Settings.EditorIndex].Id, location).ConfigureAwait(true);
        }
        catch (InvalidOperationException exception)
        {
            AddLog(new LogWritten(_timeProvider.GetLocalNow(), LogSeverity.Error, Strings.SettingsEditor, exception.Message));
        }
    }

    private Task RunFailedAsync()
    {
        var failed = Tree.Modules.SelectMany(node => node.GetTestNodes()).Where(node => node.Status is TestStatus.Failed or TestStatus.Aborted);

        return SendAsync(new StartRun(_session, new TestSelection([], [.. failed.Select(node => node.Test!.Key)])));
    }

    private Task RunAllAsync()
    {
        if (!Tree.IsFiltered)
        {
            return SendAsync(new StartRun(_session, TestSelection.All));
        }

        return RunMatchingAsync(Tree.Modules, untilFailure: false);
    }

    private Task RunSelectedAsync(bool untilFailure)
    {
        if (Tree.IsFiltered)
        {
            return RunMatchingAsync(_selectedNodes, untilFailure);
        }

        return HasSelectedTests ? SendAsync(new StartRun(_session, GetSelection(), untilFailure)) : Task.CompletedTask;
    }

    private Task RunMatchingAsync(IEnumerable<TestNode> roots, bool untilFailure)
    {
        var tests = roots.SelectMany(node => node.GetTestNodes())
            .Where(node => node.IsMatch)
            .Select(node => node.Test!.Key)
            .Distinct()
            .ToList();

        return tests.Count > 0 ? SendAsync(new StartRun(_session, new TestSelection([], tests), untilFailure)) : Task.CompletedTask;
    }

    private bool HasSelectedTests => _selectedNodes.Any(node => node.TestCount > 0 && (!Tree.IsFiltered || node.IsMatch));

    /// <summary>Whole modules for the selected assemblies, and the tests of the other rows that those modules do not contain.</summary>
    private TestSelection GetSelection()
    {
        var modules = _selectedNodes
            .Where(node => node.Kind is TestNodeKind.Module)
            .SelectMany(node => node.GetTests().Take(1), (_, test) => test.Key.Module)
            .Distinct()
            .ToList();
        var tests = _selectedNodes
            .Where(node => node.Kind is not TestNodeKind.Module)
            .SelectMany(node => node.GetTests(), (_, test) => test.Key)
            .Where(test => !modules.Contains(test.Module))
            .Distinct()
            .ToList();

        return new TestSelection(modules, tests);
    }

    private void SelectFailure(bool forward)
    {
        if (Tree.FindNext(SelectedNode, forward, TestStatus.Failed, TestStatus.Aborted) is { } node)
        {
            Select(node);
        }
    }

    private void Select(TestNode node)
    {
        // A list of results can name a test that the filter hides.
        if (!node.IsMatch)
        {
            ResetFilter();
        }

        ChangeTree(() => Tree.Reveal(node));
        SelectedNode = node;
    }

    private void SetLayout(TestGrouping grouping, TestSorting sorting)
    {
        Settings.Change(settings => settings with { Grouping = grouping, Sorting = sorting });
        ApplyLayout();
    }

    private void ApplyLayout()
    {
        var (grouping, sorting) = (Settings.Current.Grouping, Settings.Current.Sorting);

        for (var index = 0; index < Groupings.Count; index++)
        {
            Groupings[index].IsSelected = index == (int)grouping;
        }

        for (var index = 0; index < Sortings.Count; index++)
        {
            Sortings[index].IsSelected = index == (int)sorting;
        }

        ChangeTree(() => Tree.SetLayout(grouping, sorting));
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

    private void ResetFilter()
    {
        foreach (var counter in Counters)
        {
            counter.IsActive = false;
        }

        SearchText = string.Empty;
    }

    private void ApplyFilter()
    {
        ChangeTree(() => Tree.SetFilter(SearchText, [.. Counters.Where(counter => counter.IsActive).Select(counter => counter.Status)]));
        RunAll.Label = Tree.IsFiltered ? Strings.ActionRunMatching : Strings.ActionRunAll;
        NotifyCommands();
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

                await InvokeAsync(() => Handle(batch)).ConfigureAwait(false);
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
                    await InvokeAsync(OnTick).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
    }

    /// <summary>Handles events in their order. Results that follow each other are applied together, because each time can concern the whole tree.</summary>
    private void Handle(List<EngineEvent> batch)
    {
        var updates = new List<TestUpdate>();

        foreach (var engineEvent in batch)
        {
            if (engineEvent is TestsUpdated updated)
            {
                updates.AddRange(updated.Session == _session ? updated.Updates : []);
                continue;
            }

            ApplyUpdates();
            Handle(engineEvent);
        }

        ApplyUpdates();

        void ApplyUpdates()
        {
            if (updates.Count > 0)
            {
                Apply(updates);
                updates.Clear();
            }
        }
    }

    private void Handle(EngineEvent engineEvent)
    {
        switch (engineEvent)
        {
            case WorkspaceChanged changed:
                _activity = changed.Activity;
                SetSources(changed.Sources);
                _attachments.Keep(changed.Modules);
                ChangeTree(() => Tree.SetModules(changed.Modules));
                UpdateCounters();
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
                _iteration = 1;
                SetRunning(true);
                UpdateElapsed();
                break;
            case RunRepeated repeated when repeated.Session == _session:
                _iteration = repeated.Iteration;
                _runTotal = 0;
                OnPropertyChanged(nameof(StatusMessage));
                break;
            case ModuleRunStarted started when started.Session == _session:
                _backend = started.Backend;
                _attachments.ForgetModule(started.Module);
                OnPropertyChanged(nameof(Backend));
                break;
            case ArtifactProduced artifact when artifact.Session == _session:
                _attachments.Add(artifact);

                if (artifact.Test is { } test ? SelectedNode?.Test?.Key == test : SelectedNode?.ModuleKey == artifact.Module)
                {
                    Details.Refresh();
                }

                break;
            case RunFinished finished when finished.Session == _session:
                _elapsed = finished.Duration;
                SetRunning(false);
                ChangeTree(Tree.Sort);
                UpdateCounters();
                OnPropertyChanged(nameof(ElapsedText));
                break;
            case TestDetailsLoaded loaded when loaded.Session == _session:
                Details.SetDetails(loaded);
                OpenSource.Command.NotifyCanExecuteChanged();
                break;
            case LogWritten written:
                AddLog(written);
                break;
        }
    }

    private void SetSources(IReadOnlyList<string> sources)
    {
        var added = sources.Except(_sources).ToList();

        if (added.Count > 0)
        {
            Settings.AddRecentFiles(added);
        }
        else if (sources.Count == _sources.Count)
        {
            return;
        }

        _sources = sources;

        if (sources.Count == 0)
        {
            _hasRun = false;
            _backend = string.Empty;
            ResetFilter();
            OnPropertyChanged(nameof(Backend));
            OnPropertyChanged(nameof(ElapsedText));
        }

        OnPropertyChanged(nameof(SourceTitle));
        OnPropertyChanged(nameof(WindowTitle));
    }

    private void Apply(IReadOnlyList<TestUpdate> updates)
    {
        _attachments.ForgetTests(updates.Where(update => update.Status is TestStatus.Pending).Select(update => update.Test));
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
        OnPropertyChanged(nameof(HasNoMatch));
    }

    private void SetRunning(bool isRunning)
    {
        Volatile.Write(ref _isRunning, isRunning);
        _isStopping = false;
        NotifyActivity();
    }

    private void OnTick()
    {
        UpdateElapsed();

        if (Tree.FlagHangingTests() && SelectedNode is { IsHanging: true } hanging)
        {
            Details.Show(hanging);
        }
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
        Results = new ResultSummary(
            Tree.GetCount(TestStatus.Passed),
            Tree.GetCount(TestStatus.Failed) + Tree.GetCount(TestStatus.Aborted),
            Tree.GetCount(TestStatus.Skipped) + Tree.GetCount(TestStatus.Inconclusive),
            Tree.GetCount(TestStatus.NotRun) + waiting);
        HasFailures = Results.Failed > 0;
        OnPropertyChanged(nameof(Results));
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
        foreach (var action in new[] { Build, Refresh, RunAll, RunSelected, RunFailed, RunUntilFailure, Repeat, Stop, NextFailure, PreviousFailure, OpenSource, CopyName, CopyDetails, CloseAll })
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

        Log.Add(new LogEntry(entry, OpenSourceAsync));

        if (entry.Severity is LogSeverity.Error)
        {
            _errorCount++;
            IsLogVisible = true;
            OnPropertyChanged(nameof(LogSummary));
        }
    }
}

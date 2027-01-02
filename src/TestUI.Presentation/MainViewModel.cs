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
    /// <summary>Extension of the files of saved sessions.</summary>
    public const string SessionFileExtension = ".testuisession";

    private const int MaxLogEntries = 1000;
    private const int MaxEventsPerUpdate = 64;

    private static readonly Uri _repository = new("https://github.com/joeltankam/dotnet-testui");
    private static readonly string?[] _configurations = [null, "Debug", "Release"];

    private static readonly string[] _supportedExtensions = [".sln", ".slnx", ".slnf", ".csproj", ".fsproj", ".vbproj", ".dll", ".exe", ".trx", SessionFileExtension];

    private readonly IEngineConnection _engine;
    private readonly IUserInterface _userInterface;
    private readonly ICodeEditorLauncher _editors;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _closing = new();
    private readonly Task _pump;
    private TestSession _session;
    private WorkspaceActivity _activity;
    private IReadOnlyList<string> _sources = [];
    private int _runningSessions;
    private int _sessionNumber;
    private bool _isLogVisible;
    private bool _isSettingsOpen;
    private bool _showLabels = true;
    private bool _isClosingSessions;
    private int _errorCount;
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
        _session = CreateSession();
        Sessions = [_session];
        Details = new DetailsViewModel(OpenSourceAsync, Select, node => _session.Attachments.Get(node));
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
        Configurations = [.. _configurations.Select(configuration => new MenuOption(configuration ?? Strings.ConfigurationDefault, () => SetOptions(_session.Options with { Configuration = configuration })))];
        BuildPolicies =
        [
            new MenuOption(Strings.BuildPolicyLastBuild, () => SetOptions(_session.Options with { BuildBeforeRun = false })),
            new MenuOption(Strings.BuildPolicyBuildFirst, () => SetOptions(_session.Options with { BuildBeforeRun = true })),
        ];
        Frameworks = [new MenuOption(Strings.FrameworkAll, () => SetOptions(_session.Options with { TargetFramework = null }))];
        ShowOptions();

        Open = Create(Strings.ActionOpen, ActionIcon.Open, "Ctrl+O", OpenAsync);
        Build = Create(Strings.ActionBuild, ActionIcon.Build, "Ctrl+B", () => SendAsync(new BuildSources()), () => IsWorkspaceIdle && _sources.Count > 0);
        Refresh = Create(Strings.ActionRefresh, ActionIcon.Refresh, "F5", () => SendAsync(new RefreshTests()), () => IsWorkspaceIdle && _sources.Count > 0);
        RunAll = Create(Strings.ActionRunAll, ActionIcon.RunAll, "Ctrl+Shift+R", RunAllAsync,
            () => IsIdle && Tree.TestCount > 0 && (!Tree.IsFiltered || Tree.Modules.Any(module => module.IsMatch)));
        RunSelected = Create(Strings.ActionRunSelected, ActionIcon.Run, "Ctrl+R", () => RunSelectedAsync(untilFailure: false), () => IsIdle && HasSelectedTests);
        RunFailed = Create(Strings.ActionRunFailed, ActionIcon.RunFailed, "Ctrl+Shift+F", RunFailedAsync, () => IsIdle && HasFailures);
        RunUntilFailure = Create(Strings.ActionRunUntilFailure, ActionIcon.RunUntilFailure, string.Empty, () => RunSelectedAsync(untilFailure: true), () => IsIdle && HasSelectedTests);
        Repeat = Create(Strings.ActionRepeat, ActionIcon.Repeat, "Ctrl+T", () => SendAsync(new RepeatRun(_session.Id)), () => IsIdle && _session.HasRun);
        Stop = Create(Strings.ActionStop, ActionIcon.Stop, "Ctrl+.", StopAsync, () => _session.IsRunning || _activity is not WorkspaceActivity.Idle);
        NewSession = new UserAction(Strings.ActionNewSession, ActionIcon.None, "Ctrl+N", new RelayCommand(() => SelectedSession = AddSession()));
        RunInNewSession = Create(Strings.ActionRunInNewSession, ActionIcon.None, string.Empty, RunInNewSessionAsync, () => IsWorkspaceIdle && HasSelectedTests);
        RemoveFromSession = new UserAction(Strings.ActionRemoveFromSession, ActionIcon.None, string.Empty,
            new RelayCommand(RemoveSelectedResults, () => !_session.IsRunning && _selectedNodes.Any(node => node.TestCount > 0)));
        CloseSession = Create(Strings.ActionCloseSession, ActionIcon.None, "Ctrl+W", () => CloseSessionsAsync([_session]), () => !_isClosingSessions);
        SaveSession = Create(Strings.ActionSaveSession, ActionIcon.None, string.Empty, () => SaveSessionAsync(_session), () => !_session.IsReadOnly && _session.Results.Count > 0);
        CloseSessionCommand = new AsyncRelayCommand<TestSession>(session => CloseSessionsAsync([session!]), CanCloseSession);
        CloseOtherSessionsCommand = new AsyncRelayCommand<TestSession>(
            session => CloseSessionsAsync([.. Sessions.Where(item => item != session)]), session => CanCloseSession(session) && Sessions.Count > 1);
        CloseSessionsToTheRightCommand = new AsyncRelayCommand<TestSession>(
            session => CloseSessionsAsync([.. Sessions.Skip(Sessions.IndexOf(session!) + 1)]),
            session => CanCloseSession(session) && Sessions.IndexOf(session!) < Sessions.Count - 1);
        SaveSessionCommand = new AsyncRelayCommand<TestSession>(session => SaveSessionAsync(session!),
            session => IsOpenSession(session) && !session!.IsReadOnly && session.Results.Count > 0);
        DuplicateSessionCommand = new AsyncRelayCommand<TestSession>(session => DuplicateSessionAsync(session!),
            session => IsOpenSession(session) && !session!.IsRunning);
        StopSessionCommand = new AsyncRelayCommand<TestSession>(session => StopSessionAsync(session!),
            session => IsOpenSession(session) && session!.IsRunning);
        RunAllInSessionCommand = new AsyncRelayCommand<TestSession>(session => RunAllInSessionAsync(session!),
            session => IsOpenSession(session) && !session!.IsRunning && !session.IsReadOnly && _activity is WorkspaceActivity.Idle && Tree.TestCount > 0);
        RenameSessionCommand = new RelayCommand<TestSession>(session => session!.BeginRename(), IsOpenSession);
        NextSession = new UserAction(Strings.ActionNextSession, ActionIcon.None, "Ctrl+Tab", new RelayCommand(() => SwitchSession(1), () => Sessions.Count > 1 && !IsSettingsOpen));
        PreviousSession = new UserAction(Strings.ActionPreviousSession, ActionIcon.None, "Ctrl+Shift+Tab", new RelayCommand(() => SwitchSession(-1), () => Sessions.Count > 1 && !IsSettingsOpen));
        NextFailure = new UserAction(Strings.ActionNextFailure, ActionIcon.None, "F8", new RelayCommand(() => SelectFailure(forward: true), () => HasFailures));
        PreviousFailure = new UserAction(Strings.ActionPreviousFailure, ActionIcon.None, "Shift+F8", new RelayCommand(() => SelectFailure(forward: false), () => HasFailures));
        OpenSource = Create(Strings.ActionOpenSource, ActionIcon.Code, "F12", () => Details.SourceLocation is { } location ? OpenSourceAsync(location) : Task.CompletedTask, () => Details.SourceLocation is not null);
        CopyName = Create(Strings.ActionCopyName, ActionIcon.Copy, string.Empty, () => userInterface.CopyAsync(string.Join(Environment.NewLine, _selectedNodes.Select(DetailsViewModel.GetFullName))), () => SelectedNode is not null);
        CopyDetails = Create(Strings.ActionCopyDetails, ActionIcon.Copy, "Ctrl+Shift+C", () => userInterface.CopyAsync(Details.GetText()), () => SelectedNode is not null);
        CloseAll = Create(Strings.ActionCloseAll, ActionIcon.None, "Ctrl+Shift+W", () => SendAsync(new CloseSources()), () => IsWorkspaceIdle && _sources.Count > 0);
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
        Sessions.CollectionChanged += (_, _) => NotifyCommands();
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

    /// <summary>Choices of build configuration of the current session.</summary>
    public IReadOnlyList<MenuOption> Configurations { get; }

    /// <summary>Choices of target framework of the current session: all, then those of the modules.</summary>
    public ObservableCollection<MenuOption> Frameworks { get; }

    /// <summary>Choices of what the current session does before a run.</summary>
    public IReadOnlyList<MenuOption> BuildPolicies { get; }

    /// <summary>Counters of the tests by status.</summary>
    public IReadOnlyList<StatusCounter> Counters { get; }

    /// <summary>The open sessions. There is always at least one.</summary>
    public ObservableCollection<TestSession> Sessions { get; }

    /// <summary>The session whose results the tree shows and that runs the tests.</summary>
    public TestSession SelectedSession
    {
        get => _session;
        set
        {
            // A list control clears its selection while its items change.
            if (value is null || value == _session)
            {
                return;
            }

            _session = value;
            OnPropertyChanged();
            ShowSession();
        }
    }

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

    /// <summary>Adds an empty session and selects it.</summary>
    public UserAction NewSession { get; }

    /// <summary>Runs the selected tests in a new session.</summary>
    public UserAction RunInNewSession { get; }

    /// <summary>Forgets the results of the selected tests in the current session.</summary>
    public UserAction RemoveFromSession { get; }

    /// <summary>Closes the current session and stops its run.</summary>
    public UserAction CloseSession { get; }

    /// <summary>Saves the current session to a file, to open it later or elsewhere.</summary>
    public UserAction SaveSession { get; }

    /// <summary>Closes the specified tab, preserving the active tab when possible.</summary>
    public IAsyncRelayCommand<TestSession> CloseSessionCommand { get; }

    /// <summary>Closes all tabs except the specified tab.</summary>
    public IAsyncRelayCommand<TestSession> CloseOtherSessionsCommand { get; }

    /// <summary>Closes tabs after the specified tab in display order.</summary>
    public IAsyncRelayCommand<TestSession> CloseSessionsToTheRightCommand { get; }

    /// <summary>Saves the specified session without selecting it.</summary>
    public IAsyncRelayCommand<TestSession> SaveSessionCommand { get; }

    /// <summary>Copies an idle session into a new selected tab.</summary>
    public IAsyncRelayCommand<TestSession> DuplicateSessionCommand { get; }

    /// <summary>Stops the specified session without selecting it.</summary>
    public IAsyncRelayCommand<TestSession> StopSessionCommand { get; }

    /// <summary>Selects the specified session and runs all its tests.</summary>
    public IAsyncRelayCommand<TestSession> RunAllInSessionCommand { get; }

    /// <summary>Starts inline rename on the specified tab.</summary>
    public IRelayCommand<TestSession> RenameSessionCommand { get; }

    /// <summary>Selects the next tab, wrapping at the end.</summary>
    public UserAction NextSession { get; }

    /// <summary>Selects the previous tab, wrapping at the beginning.</summary>
    public UserAction PreviousSession { get; }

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
        NewSession, RunInNewSession, RemoveFromSession, SaveSession, CloseSession, NextSession, PreviousSession,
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
        set
        {
            if (SetProperty(ref _isSettingsOpen, value))
            {
                OnPropertyChanged(nameof(IsSessionVisible));
                NotifyCommands();
            }
        }
    }

    /// <summary>Whether the session tabs and toolbar are shown instead of the start or settings page.</summary>
    public bool IsSessionVisible => !IsEmpty && !IsSettingsOpen;

    /// <summary>Name of the opened source.</summary>
    public string SourceTitle => _sources.Count switch
    {
        0 => string.Empty,
        1 => Path.GetFileName(_sources[0]),
        _ => string.Format(CultureInfo.CurrentCulture, Strings.SeveralSources, Path.GetFileName(_sources[0]), _sources.Count - 1),
    };

    /// <summary>Title of the window.</summary>
    public string WindowTitle => _sources.Count == 0 ? "TestUI" : string.Format(CultureInfo.CurrentCulture, Strings.WindowTitle, SourceTitle);

    /// <summary>Whether the tests of the current session are running.</summary>
    public bool IsRunning => _session.IsRunning;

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
    public string ElapsedText => _session.HasRun ? DurationFormat.Format(_session.Elapsed) : string.Empty;

    /// <summary>What the application is doing.</summary>
    public string StatusMessage => _activity switch
    {
        WorkspaceActivity.Loading => Strings.ActivityLoading,
        WorkspaceActivity.Building => Strings.ActivityBuilding,
        WorkspaceActivity.Discovering => Strings.ActivityDiscovering,
        _ when _session.IsStopping => Strings.ActivityStopping,
        _ when _session.IsRunning && _session.Iteration > 1 => string.Format(CultureInfo.CurrentCulture, Strings.ActivityRepeating, _session.Iteration),
        _ when _session.IsRunning => Strings.ActivityRunning,
        _ => Strings.ActivityIdle,
    };

    /// <summary>Backend of the last run.</summary>
    public string Backend => _session.Backend;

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

    /// <summary>Whether the current session can run. Another session may be running.</summary>
    private bool IsIdle => !_session.IsRunning && !_session.IsReadOnly && _activity is WorkspaceActivity.Idle;

    /// <summary>Whether the sources can change: no session runs and nothing loads or builds.</summary>
    private bool IsWorkspaceIdle => _runningSessions == 0 && _activity is WorkspaceActivity.Idle;

    /// <summary>Whether the current session holds nothing: no run, no results.</summary>
    private bool IsSessionBlank => !_session.HasRun && !_session.IsRunning && !_session.IsReadOnly && !_session.IsImported && _session.Results.Count == 0;

    /// <summary>Opens and runs tests as <c>dotnet test</c> would.</summary>
    public Task LaunchAsync(string workingDirectory, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // dotnet test does not read results files, so a command line made only of them opens them.
        if (arguments.Count > 0 && arguments.All(IsResultsFile))
        {
            return OpenFilesAsync([.. arguments.Select(argument => Path.GetFullPath(argument, workingDirectory))]);
        }

        // A second launch must not replace the results of the first one.
        if (!IsSessionBlank)
        {
            SelectedSession = AddSession();
        }

        return SendAsync(new Launch(_session.Id, workingDirectory, arguments));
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

        foreach (var path in supported.Where(IsResultsFile))
        {
            await ImportResultsAsync(Path.GetFullPath(path)).ConfigureAwait(true);
        }

        var sources = supported.Where(path => !IsResultsFile(path)).ToList();

        if (sources.Count > 0)
        {
            await SendAsync(new OpenSources(sources)).ConfigureAwait(true);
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

        return SendAsync(new StartRun(_session.Id, new TestSelection([], [.. failed.Select(node => node.Test!.Key)])));
    }

    private Task RunAllAsync()
    {
        if (!Tree.IsFiltered)
        {
            return SendAsync(new StartRun(_session.Id, TestSelection.All));
        }

        return RunMatchingAsync(Tree.Modules, untilFailure: false);
    }

    private Task RunSelectedAsync(bool untilFailure)
    {
        if (Tree.IsFiltered)
        {
            return RunMatchingAsync(_selectedNodes, untilFailure);
        }

        return HasSelectedTests ? SendAsync(new StartRun(_session.Id, GetSelection(), untilFailure)) : Task.CompletedTask;
    }

    private Task RunMatchingAsync(IEnumerable<TestNode> roots, bool untilFailure)
    {
        var selection = GetMatchingSelection(roots);

        return selection.Tests.Count > 0 ? SendAsync(new StartRun(_session.Id, selection, untilFailure)) : Task.CompletedTask;
    }

    private static TestSelection GetMatchingSelection(IEnumerable<TestNode> roots)
    {
        var tests = roots.SelectMany(node => node.GetTestNodes())
            .Where(node => node.IsMatch)
            .Select(node => node.Test!.Key)
            .Distinct()
            .ToList();

        return new TestSelection([], tests);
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
        var session = _session;
        if (_activity is not WorkspaceActivity.Idle)
        {
            await SendAsync(new CancelWorkspaceActivity()).ConfigureAwait(true);
        }

        if (session.IsRunning)
        {
            await StopSessionAsync(session).ConfigureAwait(true);
        }
    }

    private async Task StopSessionAsync(TestSession session)
    {
        var force = session.IsStopping;
        session.IsStopping = true;
        NotifyActivity();
        await SendAsync(new StopRun(session.Id, force)).ConfigureAwait(true);
    }

    private static bool IsResultsFile(string path)
    {
        return IsTrxFile(path) || Path.GetExtension(path).Equals(SessionFileExtension, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsTrxFile(string path)
    {
        return Path.GetExtension(path).Equals(".trx", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Shows a results or session file in a new session, which replaces the current one when it has nothing to lose.
    /// </summary>
    private Task ImportResultsAsync(string path)
    {
        var session = new TestSession(Path.GetFileNameWithoutExtension(path), OpenFileAsync) { IsReadOnly = IsTrxFile(path), IsImported = true };
        var replaced = Sessions.Count == 1 && IsSessionBlank ? _session : null;
        Sessions.Add(session);
        SelectedSession = session;

        if (replaced is not null)
        {
            Sessions.Remove(replaced);
            _ = SendAsync(new CloseSession(replaced.Id));
        }

        return SendAsync(new ImportResults(session.Id, path));
    }

    private TestSession CreateSession()
    {
        return new TestSession(string.Format(CultureInfo.CurrentCulture, Strings.SessionName, ++_sessionNumber), OpenFileAsync);
    }

    private TestSession AddSession()
    {
        var session = CreateSession();
        Sessions.Add(session);

        return session;
    }

    private Task RunInNewSessionAsync()
    {
        var selection = Tree.IsFiltered ? GetMatchingSelection(_selectedNodes) : GetSelection();
        SelectedSession = AddSession();

        return SendAsync(new StartRun(_session.Id, selection));
    }

    private async Task SaveSessionAsync(TestSession session)
    {
        if (await _userInterface.PickSessionFileAsync(session.Name).ConfigureAwait(true) is { } path)
        {
            await SendAsync(new SaveSession(session.Id, path, session.Name, session.Options)).ConfigureAwait(true);
        }
    }

    private void RemoveSelectedResults()
    {
        var tests = _selectedNodes.SelectMany(node => node.GetTests(), (_, test) => test.Key).ToHashSet();
        _session.Remove(tests);
        Apply([.. tests.Select(test => new TestUpdate(test, TestStatus.NotRun, null, null))], record: false);
    }

    private bool IsOpenSession(TestSession? session)
    {
        return session is not null && Sessions.Contains(session);
    }

    private bool CanCloseSession(TestSession? session)
    {
        return !_isClosingSessions && IsOpenSession(session);
    }

    /// <summary>Moves a tab without changing the active session.</summary>
    public void MoveSession(int from, int to)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(from);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(from, Sessions.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(to);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(to, Sessions.Count);
        Sessions.Move(from, to);
    }

    private void SwitchSession(int offset)
    {
        SelectedSession = Sessions[(Sessions.IndexOf(_session) + offset + Sessions.Count) % Sessions.Count];
    }

    private async Task RunAllInSessionAsync(TestSession session)
    {
        SelectedSession = session;
        await SendAsync(new StartRun(session.Id, TestSelection.All)).ConfigureAwait(true);
    }

    private async Task DuplicateSessionAsync(TestSession session)
    {
        var copy = new TestSession(string.Format(CultureInfo.CurrentCulture, Strings.SessionCopyName, session.Name), OpenFileAsync)
        {
            Options = session.Options,
            IsReadOnly = session.IsReadOnly,
            IsImported = true,
            HasRun = session.HasRun,
            Elapsed = session.Elapsed,
            Backend = session.Backend,
        };
        session.Attachments.CopyTo(copy.Attachments);
        Sessions.Insert(Sessions.IndexOf(session) + 1, copy);
        SelectedSession = copy;
        await SendAsync(new DuplicateSession(session.Id, copy.Id, [.. session.Results.Select(result => result.Test)])).ConfigureAwait(true);
    }

    /// <summary>Confirms once for a batch and replaces the last session with a blank one.</summary>
    private async Task CloseSessionsAsync(IReadOnlyList<TestSession> sessions)
    {
        _isClosingSessions = true;
        NotifyCommands();

        try
        {
            var running = sessions.Where(session => session.IsRunning).ToList();

            if (running.Count > 0 && !await _userInterface.ConfirmAsync(Strings.ConfirmCloseSessions,
                string.Format(CultureInfo.CurrentCulture, Strings.ConfirmCloseSessionsMessage, string.Join(Environment.NewLine, running.Select(session => session.Name))),
                Strings.ActionCloseSession).ConfigureAwait(true))
            {
                return;
            }

            var remaining = Sessions.Except(sessions).ToList();
            var index = Sessions.IndexOf(_session);

            if (remaining.Count == 0)
            {
                var blank = CreateSession();
                Sessions.Add(blank);
                remaining.Add(blank);
            }

            if (sessions.Contains(_session))
            {
                SelectedSession = Sessions.Skip(index + 1).FirstOrDefault(remaining.Contains) ?? remaining.Last();
            }

            foreach (var closed in sessions)
            {
                Sessions.Remove(closed);

                if (closed.IsRunning)
                {
                    SetRunning(closed, isRunning: false);
                }

                await SendAsync(new CloseSession(closed.Id)).ConfigureAwait(true);
            }
        }
        finally
        {
            _isClosingSessions = false;
            NotifyCommands();
        }
    }

    /// <summary>Shows the results and the run of the current session.</summary>
    private void ShowSession()
    {
        ChangeTree(() => Tree.ReplaceResults(_session.Results));
        ChangeTree(Tree.Sort);
        Details.Show(SelectedNode);
        RequestDetails();
        UpdateCounters();
        OnPropertyChanged(nameof(Backend));
        OnPropertyChanged(nameof(ElapsedText));
        ShowOptions();
        NotifyActivity();
    }

    private void SetOptions(SessionOptions options)
    {
        _session.Options = options;
        ShowOptions();
        _ = SendAsync(new SetSessionOptions(_session.Id, options));
    }

    private void ShowOptions()
    {
        var options = _session.Options;

        for (var index = 0; index < Configurations.Count; index++)
        {
            Configurations[index].IsSelected = _configurations[index] == options.Configuration;
        }

        for (var index = 0; index < Frameworks.Count; index++)
        {
            Frameworks[index].IsSelected = index == 0 ? options.TargetFramework is null : Frameworks[index].Label == options.TargetFramework;
        }

        BuildPolicies[0].IsSelected = !options.BuildBeforeRun;
        BuildPolicies[1].IsSelected = options.BuildBeforeRun;
    }

    private void UpdateFrameworks(IReadOnlyList<ModuleSnapshot> modules)
    {
        var frameworks = modules.Select(module => module.Module.TargetFramework).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

        if (frameworks.SequenceEqual(Frameworks.Skip(1).Select(option => option.Label)))
        {
            return;
        }

        while (Frameworks.Count > 1)
        {
            Frameworks.RemoveAt(Frameworks.Count - 1);
        }

        foreach (var framework in frameworks)
        {
            Frameworks.Add(new MenuOption(framework, () => SetOptions(_session.Options with { TargetFramework = framework })));
        }

        ShowOptions();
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
            _ = SendAsync(new LoadTestDetails(_session.Id, test.Key));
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
                if (Volatile.Read(ref _runningSessions) > 0)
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
                if (updated.Session == _session.Id)
                {
                    updates.AddRange(updated.Updates);
                }
                else
                {
                    FindSession(updated.Session)?.Record(updated.Updates);
                }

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

                foreach (var session in Sessions)
                {
                    session.Attachments.Keep(changed.Modules);
                }

                UpdateFrameworks(changed.Modules);
                ChangeTree(() => Tree.SetModules(changed.Modules));
                UpdateCounters();
                NotifyActivity();
                break;
            case TestsDiscovered discovered:
                ChangeTree(() => Tree.SetTests(discovered.Module, discovered.Tests));
                UpdateCounters();
                break;
            case SessionEvent sessionEvent when FindSession(sessionEvent.Session) is { } session:
                Handle(session, sessionEvent);
                break;
            case LogWritten written:
                AddLog(written);
                break;
        }
    }

    /// <summary>Updates a session, and the window when it shows that session.</summary>
    private void Handle(TestSession session, SessionEvent sessionEvent)
    {
        var isShown = session == _session;

        switch (sessionEvent)
        {
            case RunStarted:
                session.RunStartedAt = _timeProvider.GetTimestamp();
                session.HasRun = true;
                session.RunTotal = 0;
                session.Iteration = 1;
                SetRunning(session, isRunning: true);
                UpdateElapsed();
                break;
            case RunRepeated repeated:
                session.Iteration = repeated.Iteration;
                session.RunTotal = 0;
                OnPropertyChanged(nameof(StatusMessage));
                break;
            case ModuleRunStarted started:
                session.Backend = started.Backend;
                session.Attachments.ForgetModule(started.Module);
                OnPropertyChanged(nameof(Backend));
                break;
            case ArtifactProduced artifact:
                session.Attachments.Add(artifact);

                if (isShown && (artifact.Test is { } test ? SelectedNode?.Test?.Key == test : SelectedNode?.ModuleKey == artifact.Module))
                {
                    Details.Refresh();
                }

                break;
            case RunFinished finished:
                session.Elapsed = finished.Duration;
                SetRunning(session, isRunning: false);

                if (isShown)
                {
                    ChangeTree(Tree.Sort);
                    UpdateCounters();
                    OnPropertyChanged(nameof(ElapsedText));
                }

                break;
            case SessionRestored restored:
                session.Name = restored.Name;
                session.Options = restored.Options;

                if (isShown)
                {
                    ShowOptions();
                }

                break;
            case TestDetailsLoaded loaded when isShown:
                Details.SetDetails(loaded);
                OpenSource.Command.NotifyCanExecuteChanged();
                break;
        }
    }

    private TestSession? FindSession(SessionId id)
    {
        return Sessions.FirstOrDefault(session => session.Id == id);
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
            foreach (var session in Sessions)
            {
                session.Clear();
            }

            ResetFilter();
            OnPropertyChanged(nameof(Backend));
            OnPropertyChanged(nameof(ElapsedText));
        }

        OnPropertyChanged(nameof(SourceTitle));
        OnPropertyChanged(nameof(WindowTitle));
    }

    /// <summary>Shows results of the current session, which keeps them unless they only show that it forgot them.</summary>
    private void Apply(IReadOnlyList<TestUpdate> updates, bool record = true)
    {
        if (record)
        {
            _session.Record(updates);
        }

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

    private void SetRunning(TestSession session, bool isRunning)
    {
        if (session.IsRunning != isRunning)
        {
            Volatile.Write(ref _runningSessions, _runningSessions + (isRunning ? 1 : -1));
        }

        session.IsRunning = isRunning;
        session.IsStopping = false;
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
        if (_session.IsRunning)
        {
            _session.Elapsed = _timeProvider.GetElapsedTime(_session.RunStartedAt);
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
        var session = _session;
        session.RunTotal = Math.Max(session.RunTotal, waiting);
        Progress = !session.HasRun ? 0 : session.IsRunning && session.RunTotal > 0 ? 100.0 * (session.RunTotal - waiting) / session.RunTotal : session.IsRunning ? 0 : 100;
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
        Stop.Label = _session.IsStopping ? Strings.ActionForceStop : Strings.ActionStop;
        Stop.Icon = _session.IsStopping ? ActionIcon.ForceStop : ActionIcon.Stop;
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsSessionVisible));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsIndeterminate));
        OnPropertyChanged(nameof(StatusMessage));
        NotifyCommands();
    }

    private void NotifyCommands()
    {
        foreach (var action in new[] { Build, Refresh, RunAll, RunSelected, RunFailed, RunUntilFailure, Repeat, Stop, NextFailure, PreviousFailure, OpenSource, CopyName, CopyDetails, CloseAll, RunInNewSession, RemoveFromSession, CloseSession, SaveSession, NextSession, PreviousSession })
        {
            action.Command.NotifyCanExecuteChanged();
        }

        foreach (var command in new IRelayCommand[] { CloseSessionCommand, CloseOtherSessionsCommand, CloseSessionsToTheRightCommand, SaveSessionCommand, DuplicateSessionCommand, StopSessionCommand, RunAllInSessionCommand, RenameSessionCommand })
        {
            command.NotifyCanExecuteChanged();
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

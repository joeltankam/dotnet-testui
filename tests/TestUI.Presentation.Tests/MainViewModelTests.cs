using System.Collections.Specialized;
using System.Threading.Channels;

using TestUI.Contracts;

namespace TestUI.Presentation.Tests;

[TestFixture(TestOf = typeof(MainViewModel))]
internal sealed class MainViewModelTests
{
    private static readonly ModuleKey _module = new("Tests");

    private FakeEngine _engine = null!;
    private FakeUserInterface _userInterface = null!;
    private FakeSettings _settings = null!;
    private FakeEditors _editors = null!;
    private MainViewModel _viewModel = null!;

    private SessionId Session => _engine.Commands.OfType<StartRun>().Last().Session;

    [SetUp]
    public void CreateViewModel()
    {
        _engine = new FakeEngine();
        _userInterface = new FakeUserInterface();
        _settings = new FakeSettings();
        _editors = new FakeEditors();
        _viewModel = new MainViewModel(_engine, _userInterface, _settings, _editors, TimeProvider.System);
    }

    [TearDown]
    public async Task DisposeViewModelAsync()
    {
        await _viewModel.DisposeAsync();
        await _engine.DisposeAsync();
    }

    [Test]
    public async Task Open_ShouldSendTheChosenFiles()
    {
        _userInterface.Files = ["a.slnx"];

        await ExecuteAsync(_viewModel.Open);

        Assert.That(((OpenSources)_engine.Commands.Single()).Paths, Is.EqualTo(new[] { "a.slnx" }));
    }

    [Test]
    public async Task OpenFilesAsync_ShouldRefuseUnsupportedFiles_AndOpenTheOthers()
    {
        await _viewModel.OpenFilesAsync(["notes.txt", "a.csproj"]);

        Assert.That(((OpenSources)_engine.Commands.Single()).Paths, Is.EqualTo(new[] { "a.csproj" }));
        Assert.That(_viewModel.Log.Single().Source, Is.EqualTo("notes.txt"));
        Assert.That(_viewModel.IsLogVisible, Is.True);
    }

    [Test]
    public async Task OpenFilesAsync_ShouldShowAResultsFileInASessionThatCannotRun()
    {
        var path = Path.GetFullPath("run.trx");

        await _viewModel.OpenFilesAsync([path]);

        var import = _engine.Commands.OfType<ImportResults>().Single();
        Assert.That((_viewModel.SelectedSession.Name, _viewModel.SelectedSession.IsReadOnly), Is.EqualTo(("run", true)));
        Assert.That((import.Session, import.Path), Is.EqualTo((_viewModel.SelectedSession.Id, path)));
        Assert.That(_viewModel.Sessions, Has.Count.EqualTo(1));
        Assert.That(_viewModel.RunAll.Command.CanExecute(null), Is.False);
    }

    [Test]
    public async Task OpenFilesAsync_ShouldRestoreASavedSession()
    {
        var path = Path.GetFullPath("saved.testuisession");
        var options = new SessionOptions { Configuration = "Release" };

        await _viewModel.OpenFilesAsync([path]);
        var session = _viewModel.SelectedSession;
        await RaiseAsync(new SessionRestored(session.Id, "Nightly", options));

        Assert.That(_engine.Commands.OfType<ImportResults>().Single(), Is.EqualTo(new ImportResults(session.Id, path)));
        Assert.That((session.Name, session.Options, session.IsReadOnly), Is.EqualTo(("Nightly", options, false)));
        Assert.That(_viewModel.Configurations.Single(option => option.IsSelected).Label, Is.EqualTo("Release"));
    }

    [Test]
    public async Task OpenFilesAsync_ShouldOpenEachSavedSessionInItsOwnSession()
    {
        await _viewModel.OpenFilesAsync([Path.GetFullPath("first.testuisession"), Path.GetFullPath("second.testuisession")]);

        Assert.That(_viewModel.Sessions.Select(session => session.Name), Is.EqualTo(new[] { "first", "second" }));
    }

    [Test]
    public async Task SaveSession_ShouldSaveTheCurrentSession_WhereTheUserChooses()
    {
        await OpenAsync();
        await StartRunAsync();
        _userInterface.SessionFile = Path.GetFullPath("saved.testuisession");

        await ExecuteAsync(_viewModel.SaveSession);

        Assert.That(_engine.Commands.OfType<SaveSession>().Single(), Is.EqualTo(new SaveSession(_viewModel.SelectedSession.Id, _userInterface.SessionFile, _viewModel.SelectedSession.Name, SessionOptions.Default)));
    }

    [Test]
    public async Task LaunchAsync_ShouldUseTheCurrentSession_WhenItIsBlank()
    {
        await _viewModel.LaunchAsync(".", ["a.slnx"]);

        Assert.That(_engine.Commands.OfType<Launch>().Single().Session, Is.EqualTo(_viewModel.SelectedSession.Id));
        Assert.That(_viewModel.Sessions, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task LaunchAsync_ShouldKeepTheResultsOfTheFirstLaunch_InTheirSession()
    {
        await OpenAsync();
        await StartRunAsync();
        var first = _viewModel.SelectedSession;

        await _viewModel.LaunchAsync(".", ["a.slnx"]);

        Assert.That(_viewModel.Sessions, Has.Count.EqualTo(2));
        Assert.That(_viewModel.SelectedSession, Is.Not.SameAs(first));
        Assert.That(_engine.Commands.OfType<Launch>().Single().Session, Is.EqualTo(_viewModel.SelectedSession.Id));
    }

    [Test]
    public async Task SessionOptions_ShouldBelongToTheirSession()
    {
        await RaiseAsync(new WorkspaceChanged(["tests.slnx"], [new ModuleSnapshot(new TestModule(_module, "Tests", TestPlatform.TestingPlatform, "tests.dll", null, "net8.0"), ModuleState.Ready, null)], WorkspaceActivity.Idle));
        var first = _viewModel.SelectedSession;

        _viewModel.Configurations.Single(option => option.Label == "Release").Select.Execute(null);
        _viewModel.Frameworks.Single(option => option.Label == "net8.0").Select.Execute(null);
        _viewModel.NewSession.Command.Execute(null);

        Assert.That(_engine.Commands.OfType<SetSessionOptions>().Last(), Is.EqualTo(new SetSessionOptions(first.Id, new SessionOptions { Configuration = "Release", TargetFramework = "net8.0" })));
        Assert.That(_viewModel.Configurations[0].IsSelected && _viewModel.Frameworks[0].IsSelected, Is.True);

        _viewModel.SelectedSession = first;

        Assert.That(_viewModel.Configurations.Single(option => option.IsSelected).Label, Is.EqualTo("Release"));
        Assert.That(_viewModel.Frameworks.Single(option => option.IsSelected).Label, Is.EqualTo("net8.0"));
    }

    [Test]
    public async Task Commands_ShouldBeAvailable_OnlyWhenTheyMakeSense()
    {
        Assert.That(GetAvailable(), Is.Empty);

        await OpenAsync();
        Assert.That(GetAvailable(), Is.EqualTo(new[] { "Build", "Refresh", "Run all" }));

        await StartRunAsync();
        Assert.That(GetAvailable(), Is.EqualTo(new[] { "Stop" }));

        await RaiseAsync(new RunFinished(Session, RunId.New(), RunOutcome.Completed, TimeSpan.FromSeconds(1)));
        Assert.That(GetAvailable(), Is.EqualTo(new[] { "Build", "Refresh", "Run all", "Repeat last run" }));
    }

    [Test]
    public async Task RunSelected_ShouldRunTheTestsOfTheGroup()
    {
        await OpenAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Rows[2];

        await ExecuteAsync(_viewModel.RunSelected);

        var selection = _engine.Commands.OfType<StartRun>().Single().Selection;
        Assert.That(selection.Modules, Is.Empty);
        Assert.That(selection.Tests.Select(test => test.Uid), Is.EquivalentTo(new[] { "A", "B" }));
    }

    [Test]
    public async Task RunSelected_ShouldRunTheModule_WhenItIsSelected()
    {
        await OpenAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Rows[0];

        await ExecuteAsync(_viewModel.RunSelected);

        Assert.That(_engine.Commands.OfType<StartRun>().Single().Selection.Modules, Is.EqualTo(new[] { _module }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Run_ShouldOnlyIncludeMatchingTests_WhenTheTreeIsFiltered(bool selected)
    {
        await OpenAsync();
        _viewModel.SearchText = "class:Circle -B";
        var expected = new TestKey(_module, "A");
        _viewModel.SelectedNode = _viewModel.Tree.Rows[0];
        _viewModel.SetExpanded(_viewModel.Tree.Rows[0], false);

        await ExecuteAsync(selected ? _viewModel.RunSelected : _viewModel.RunAll);

        var selection = _engine.Commands.OfType<StartRun>().Single().Selection;
        Assert.That(selection.Modules, Is.Empty);
        Assert.That(selection.Tests, Is.EqualTo(new[] { expected }));
    }

    [Test]
    public async Task RunAll_ShouldBeUnavailable_WhenTheFilterHasNoMatches()
    {
        await OpenAsync();
        _viewModel.SearchText = "a-name-that-does-not-exist";

        Assert.That(_viewModel.RunAll.Command.CanExecute(null), Is.False);
    }

    [Test]
    public async Task RunSelected_ShouldRunEachTestOfTheSelectedRowsOnce()
    {
        await OpenAsync();
        var group = _viewModel.Tree.Rows[2];

        _viewModel.Select([group, group.Children[0]], [group.Children[0]]);
        await ExecuteAsync(_viewModel.RunSelected);

        Assert.That(_engine.Commands.OfType<StartRun>().Single().Selection.Tests.Select(test => test.Uid), Is.EqualTo(new[] { "A", "B" }));
        Assert.That(_viewModel.SelectedNode, Is.SameAs(group.Children[0]));
    }

    [Test]
    public async Task RunSelected_ShouldLeaveOutTheTestsOfASelectedModule()
    {
        await OpenAsync();
        var module = _viewModel.Tree.Rows[0];

        _viewModel.Select([module, _viewModel.Tree.Rows[2]], []);
        await ExecuteAsync(_viewModel.RunSelected);

        var selection = _engine.Commands.OfType<StartRun>().Single().Selection;
        Assert.That(selection.Modules, Is.EqualTo(new[] { _module }));
        Assert.That(selection.Tests, Is.Empty);
        Assert.That(_viewModel.SelectedNode, Is.SameAs(module));
    }

    [Test]
    public async Task SelectedNode_ShouldKeepTheOtherRows_OnlyWhenItIsOneOfThem()
    {
        await OpenAsync();
        var rows = _viewModel.Tree.Rows;
        _viewModel.Select([rows[0], rows[2]], [rows[2]]);

        _viewModel.SelectedNode = rows[0];
        Assert.That(_viewModel.SelectedNodes, Is.EqualTo(new[] { rows[0], rows[2] }));

        _viewModel.SelectedNode = rows[1];
        Assert.That(_viewModel.SelectedNodes, Is.EqualTo(new[] { rows[1] }));
    }

    [Test]
    public async Task CopyName_ShouldCopyTheNameOfEverySelectedRow()
    {
        await OpenAsync();
        var group = _viewModel.Tree.Rows[2];

        _viewModel.Select([.. group.Children], []);
        await ExecuteAsync(_viewModel.CopyName);

        Assert.That(_userInterface.Copied, Is.EqualTo($"Shapes.Circle.A{Environment.NewLine}Shapes.Circle.B"));
    }

    [Test]
    public async Task Run_ShouldUpdateCountersAndProgress()
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Pending), ("B", TestStatus.Pending));

        await UpdateAsync(("A", TestStatus.Failed));

        Assert.That(_viewModel.Progress, Is.EqualTo(50));
        Assert.That(_viewModel.HasFailures, Is.True);
        Assert.That(_viewModel.Counters.Single(counter => counter.Status is TestStatus.Failed).Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Stop_ShouldForce_WhenPressedTwice()
    {
        await OpenAsync();
        await StartRunAsync();

        await ExecuteAsync(_viewModel.Stop);
        Assert.That(_viewModel.Stop.Label, Is.EqualTo(Strings.ActionForceStop));
        await ExecuteAsync(_viewModel.Stop);

        Assert.That(_engine.Commands.OfType<StopRun>().Select(stop => stop.Force), Is.EqualTo(new[] { false, true }));
    }

    [Test]
    public async Task SelectedNode_ShouldLoadDetails_WhenTheTestHasAResult()
    {
        await OpenAsync();
        _viewModel.Tree.SetAllExpanded(true);
        await StartRunAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Find(new TestKey(_module, "A"));
        Assert.That(_engine.Commands.OfType<LoadTestDetails>(), Is.Empty);

        await UpdateAsync(("A", TestStatus.Failed));
        await RaiseAsync(new TestDetailsLoaded(Session, new TestDetails(Describe("A"), TestStatus.Failed) { Message = "Broken" }, [], null));

        Assert.That(_engine.Commands.OfType<LoadTestDetails>().Single().Test.Uid, Is.EqualTo("A"));
        Assert.That(_viewModel.Details.Message, Is.EqualTo("Broken"));
    }

    [Test]
    public async Task SelectedNode_ShouldFollowTheTest_WhenTestsAreFoundAgain()
    {
        await OpenAsync();
        _viewModel.Tree.SetAllExpanded(true);
        _viewModel.SelectedNode = _viewModel.Tree.Find(new TestKey(_module, "A"));

        await RaiseAsync(new TestsDiscovered(_module, [Describe("A"), Describe("C")]));

        Assert.That(_viewModel.SelectedNode, Is.SameAs(_viewModel.Tree.Find(new TestKey(_module, "A"))));
    }

    [Test]
    public async Task SelectedNode_ShouldMoveToTheGroup_WhenItsRowIsHidden()
    {
        await OpenAsync();
        var group = _viewModel.Tree.Rows[2];
        _viewModel.SetExpanded(group, true);
        _viewModel.SelectedNode = _viewModel.Tree.Rows[3];

        _viewModel.SetExpanded(group, false);

        Assert.That(_viewModel.SelectedNode, Is.SameAs(group));
    }

    [Test]
    public async Task Commands_ShouldBeIgnored_WhenTheEngineIsClosed()
    {
        await _engine.DisposeAsync();

        Assert.That(() => _viewModel.OpenFilesAsync(["a.csproj"]), Throws.Nothing);
    }

    [Test]
    public async Task DisposeAsync_ShouldNotWaitForTheUserInterface_WhenItsThreadIsBusy()
    {
        _userInterface.IsBlocked = true;
        _engine.Raise(new LogWritten(default, LogSeverity.Information, "Test", "Never shown"));
        Assert.That(await _userInterface.Blocked.WaitAsync(TimeSpan.FromSeconds(5)), Is.True);

        Assert.That(() => _viewModel.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)), Throws.Nothing);
    }

    [Test]
    public async Task RunFailed_ShouldRunOnlyTheFailedTests()
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Passed), ("B", TestStatus.Failed));
        await FinishRunAsync();

        await ExecuteAsync(_viewModel.RunFailed);

        Assert.That(_engine.Commands.OfType<StartRun>().Last().Selection.Tests.Select(test => test.Uid), Is.EqualTo(new[] { "B" }));
    }

    [Test]
    public async Task RunUntilFailure_ShouldShowTheRepetition()
    {
        await OpenAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Rows[0];

        await ExecuteAsync(_viewModel.RunUntilFailure);
        await RaiseAsync(new RunStarted(Session, default), new RunRepeated(Session, default, 7));

        Assert.That(_engine.Commands.OfType<StartRun>().Single().UntilFailure, Is.True);
        Assert.That(_viewModel.StatusMessage, Does.Contain("7"));
    }

    [Test]
    public async Task NextFailure_ShouldGoThroughTheFailedTests_AndStartAgain()
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Failed), ("B", TestStatus.Failed));

        var visited = new List<string>();

        foreach (var action in new[] { _viewModel.NextFailure, _viewModel.NextFailure, _viewModel.NextFailure, _viewModel.PreviousFailure })
        {
            action.Command.Execute(null);
            visited.Add(_viewModel.SelectedNode!.Name);
        }

        Assert.That(visited, Is.EqualTo(new[] { "A", "B", "A", "B" }));
        Assert.That(_viewModel.Tree.Rows, Does.Contain(_viewModel.SelectedNode));
    }

    [Test]
    public async Task SelectTest_ShouldShowATestThatTheFilterHides()
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Failed));
        _viewModel.SelectedNode = _viewModel.Tree.Rows[0];
        var failed = _viewModel.Details.FailedTests.Single();
        _viewModel.SearchText = "B";

        _viewModel.Details.SelectTest.Execute(failed);

        Assert.That(_viewModel.SelectedNode, Is.SameAs(failed));
        Assert.That(_viewModel.SearchText, Is.Empty);
    }

    [Test]
    public async Task Breadcrumb_ShouldListTheGroupsAboveTheSelectionAndSelectThem()
    {
        await OpenAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Rows.Last();
        var parents = _viewModel.Details.Breadcrumb;

        Assert.That(parents, Is.Not.Empty);
        Assert.That(parents[0].HasSeparator, Is.False);
        Assert.That(parents.Skip(1).Select(crumb => crumb.HasSeparator), Is.All.True);

        _viewModel.Details.SelectTest.Execute(parents[^1].Node);

        Assert.That(_viewModel.SelectedNode, Is.SameAs(parents[^1].Node));
    }

    [Test]
    public async Task OpenSource_ShouldUseTheFailedLineAndThePreferredEditor()
    {
        await ShowFailureAsync(new SourceLocation("/src/Circle.cs", 12));
        _viewModel.Settings.EditorIndex = 1;

        await ExecuteAsync(_viewModel.OpenSource);
        _viewModel.Details.StackTrace[0].Open.Execute(null);

        Assert.That(_editors.Opened, Is.EqualTo(new[] { ("second", new SourceLocation("/src/Circle.cs", 12)), ("second", new SourceLocation("/src/Circle.cs", 12)) }));
        Assert.That(_viewModel.Details.StackTrace[0].Text, Is.EqualTo("at Circle.A()"));
        Assert.That(_viewModel.Details.StackTrace[0].File, Is.EqualTo("Circle.cs:12"));
    }

    [Test]
    public async Task ToggleFrames_ShouldShowTheFramesWithoutSource_OnDemand()
    {
        await ShowFailureAsync(new SourceLocation("/src/Circle.cs", 12));
        var mine = _viewModel.Details.StackTrace.Count;
        var text = _viewModel.Details.ToggleFramesText;

        _viewModel.Details.ToggleFrames.Execute(null);

        Assert.That(mine, Is.EqualTo(1));
        Assert.That(text, Is.EqualTo("Show 1 hidden frames"));
        Assert.That(_viewModel.Details.StackTrace.Select(frame => frame.HasFile), Is.EqualTo(new[] { true, false }));
        Assert.That(_viewModel.Details.ToggleFramesText, Is.EqualTo("Only my code"));
    }

    [Test]
    public async Task Log_ShouldOpenTheFileOfABuildError()
    {
        var location = new SourceLocation("/src/Circle.cs", 7);
        await RaiseAsync(new LogWritten(default, LogSeverity.Error, "Tests.csproj", "/src/Circle.cs(7,1): error CS1002: ; expected", location));
        var entry = _viewModel.Log.Single(log => log.HasFile);

        entry.Open.Execute(null);

        Assert.That(entry.File, Is.EqualTo("Circle.cs:7"));
        Assert.That(_editors.Opened.Single().Item2, Is.EqualTo(location));
    }

    [Test]
    public async Task OpenSource_ShouldWriteToTheLog_WhenTheEditorDoesNotStart()
    {
        await ShowFailureAsync(new SourceLocation("/src/Circle.cs", 0));

        await ExecuteAsync(_viewModel.OpenSource);

        Assert.That(_viewModel.Log.Last().Message, Is.EqualTo("Not installed"));
    }

    [Test]
    public async Task OpenSource_ShouldDoNothing_WhenTheTestHasNoLocation()
    {
        await OpenAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Find(new TestKey(_module, "A"));

        // A double click does not ask whether the command is available.
        await ExecuteAsync(_viewModel.OpenSource);

        Assert.That(_editors.Opened, Is.Empty);
    }

    [Test]
    public async Task CopyDetails_ShouldCopyEverythingAboutTheTest()
    {
        await ShowFailureAsync(new SourceLocation("/src/Circle.cs", 12));

        await ExecuteAsync(_viewModel.CopyDetails);

        Assert.That(_userInterface.Copied, Does.StartWith("Shapes.Circle.A").And.Contain("Broken").And.Contain("at Circle.A() in /src/Circle.cs:line 12"));
    }

    [Test]
    public async Task CloseAll_ShouldEmptyTheWindow()
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Passed));
        await FinishRunAsync();
        await ExecuteAsync(_viewModel.CloseAll);

        await RaiseAsync(new WorkspaceChanged([], [], WorkspaceActivity.Idle));

        Assert.That(_engine.Commands.Last(), Is.TypeOf<CloseSources>());
        Assert.That(_viewModel.IsEmpty, Is.True);
        Assert.That(_viewModel.Counters.Sum(counter => counter.Count), Is.Zero);
        Assert.That(_viewModel.WindowTitle, Is.EqualTo("TestUI"));
        Assert.That(GetAvailable(), Is.Empty);
    }

    [Test]
    public async Task RecentFiles_ShouldStartWithTheLatest()
    {
        _settings.Saved = new AppSettings { RecentFiles = ["old.slnx", "tests.slnx"] };

        await OpenAsync();

        Assert.That(_settings.Saved.RecentFiles, Is.EqualTo(new[] { "tests.slnx", "old.slnx" }));
        _viewModel.Settings.RecentFiles[0].Remove.Execute(null);
        Assert.That(_settings.Saved.RecentFiles, Is.EqualTo(new[] { "old.slnx" }));
    }

    [Test]
    public void RecentFiles_ShouldWriteToTheLog_WhenTheFileIsGone()
    {
        _viewModel.Settings.AddRecentFiles([Path.Combine(Path.GetTempPath(), "gone.slnx")]);

        _viewModel.Settings.RecentFiles[0].Open.Execute(null);

        Assert.That(_engine.Commands, Is.Empty);
        Assert.That(_viewModel.Log.Single().Source, Is.EqualTo("gone.slnx"));
    }

    [Test]
    public void Settings_ShouldSaveAndApplyTheTheme()
    {
        _viewModel.Settings.ThemeIndex = 2;

        Assert.That(_userInterface.Theme, Is.EqualTo(AppTheme.Dark));
        Assert.That(_settings.Saved.Theme, Is.EqualTo(AppTheme.Dark));
    }

    [Test]
    public void Settings_ShouldKeepTheirValues_WhenAnotherWindowSavesOthers()
    {
        _settings.Saved = _settings.Saved with { Theme = AppTheme.Dark, Grouping = Tree.TestGrouping.Category };

        _viewModel.Sortings[1].Select.Execute(null);
        _viewModel.Settings.SaveWindowSize(new WindowSize(800, 600, IsMaximized: false));
        Assert.That(_settings.Saved.Theme, Is.EqualTo(AppTheme.Dark));
        _viewModel.Settings.ThemeIndex = (int)AppTheme.Dark;

        Assert.That(_userInterface.Theme, Is.EqualTo(AppTheme.Dark));
        Assert.That(_viewModel.Groupings[0].IsSelected, Is.True);
    }

    [Test]
    public async Task Run_ShouldApplyResultsTogether_WhenTheyArriveTogether()
    {
        await OpenAsync();
        await StartRunAsync();
        var changes = 0;
        _viewModel.PropertyChanged += (_, change) => changes += change.PropertyName == nameof(MainViewModel.Results) ? 1 : 0;

        _userInterface.KeepBusy(() =>
        {
            foreach (var status in Enumerable.Repeat(TestStatus.Running, 20).Append(TestStatus.Passed))
            {
                _engine.Raise(new TestsUpdated(Session, [new TestUpdate(new TestKey(_module, "A"), status, null, null)]));
            }
        });
        await RaiseAsync();

        // The first event can be taken alone, before the others arrive.
        Assert.That(changes, Is.LessThanOrEqualTo(2));
        Assert.That(_viewModel.Tree.GetCount(TestStatus.Passed), Is.EqualTo(1));
    }

    [Test]
    public async Task Groupings_ShouldChangeTheTree_AndKeepTheSelection()
    {
        await OpenAsync();
        _viewModel.Tree.SetAllExpanded(true);
        _viewModel.SelectedNode = _viewModel.Tree.Find(new TestKey(_module, "B"));

        _viewModel.Groupings[1].Select.Execute(null);

        Assert.That(_viewModel.Tree.Rows.Select(row => row.Name), Does.Not.Contain("Shapes"));
        Assert.That(_viewModel.Groupings.Select(option => option.IsSelected), Is.EqualTo(new[] { false, true, false }));
        Assert.That(_viewModel.SelectedNode?.Name, Is.EqualTo("Circle").Or.EqualTo("B"));
        Assert.That(_settings.Saved.Grouping, Is.EqualTo(Tree.TestGrouping.Class));
    }

    [Test]
    public async Task Attachments_ShouldListTheFilesOfTheSelectedRow_UntilItRunsAgain()
    {
        await OpenAsync();
        await StartRunAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Find(new TestKey(_module, "A"));
        var screenshot = new ArtifactProduced(Session, _module, "shot.png", "shot.png", null, new TestKey(_module, "A"));

        await RaiseAsync(screenshot, screenshot, new ArtifactProduced(Session, _module, "run.trx", "run.trx", null));

        Assert.That(_viewModel.Details.Attachments.Select(file => file.Name), Is.EqualTo(new[] { "shot.png" }));
        _viewModel.SelectedNode = _viewModel.Tree.Rows[0];
        Assert.That(_viewModel.Details.Attachments.Select(file => file.Name), Is.EqualTo(new[] { "run.trx" }));
        _viewModel.SelectedNode = _viewModel.Tree.Find(new TestKey(_module, "A"));
        await UpdateAsync(("A", TestStatus.Pending));
        Assert.That(_viewModel.Details.HasAttachments, Is.False);
    }

    [Test]
    public async Task Attachment_ShouldOpenTheFile_OrTellThatItIsGone()
    {
        var existing = Path.GetTempFileName();
        var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        await OpenAsync();
        await StartRunAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Rows[0];
        await RaiseAsync(new ArtifactProduced(Session, _module, existing, "kept", null), new ArtifactProduced(Session, _module, missing, "gone", null));

        try
        {
            foreach (var attachment in _viewModel.Details.Attachments)
            {
                await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)attachment.Open).ExecuteAsync(null);
            }

            Assert.That(_userInterface.OpenedFiles, Is.EqualTo(new[] { existing }));
            Assert.That(_viewModel.Log.Last().Message, Is.EqualTo(Strings.AttachmentMissing));
        }
        finally
        {
            File.Delete(existing);
        }
    }

    [Test]
    public async Task SelectedSession_ShouldShowItsOwnResults_WhenSwitched()
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Failed));
        var first = _viewModel.SelectedSession;

        _viewModel.NewSession.Command.Execute(null);

        Assert.That(Status("A"), Is.EqualTo(TestStatus.NotRun));

        _viewModel.SelectedSession = first;

        Assert.That(Status("A"), Is.EqualTo(TestStatus.Failed));
    }

    [Test]
    public async Task TestsUpdated_ShouldNotChangeTheTree_WhenTheSessionIsNotShown()
    {
        await OpenAsync();
        await StartRunAsync();
        var running = Session;
        _viewModel.NewSession.Command.Execute(null);

        await RaiseAsync(new TestsUpdated(running, [new TestUpdate(new TestKey(_module, "A"), TestStatus.Passed, null, null)]));

        Assert.That(Status("A"), Is.EqualTo(TestStatus.NotRun));
        Assert.That(_viewModel.Sessions[0].IsRunning, Is.True);
    }

    [Test]
    public async Task RunInNewSession_ShouldStartTheRunInAnAddedSession()
    {
        await OpenAsync();
        await StartRunAsync();
        var first = Session;
        _viewModel.SelectedNode = _viewModel.Tree.Rows[0];

        await ExecuteAsync(_viewModel.RunInNewSession);

        Assert.That(_viewModel.Sessions, Has.Count.EqualTo(2));
        Assert.That(Session, Is.Not.EqualTo(first));
        Assert.That(_viewModel.SelectedSession, Is.SameAs(_viewModel.Sessions[1]));
    }

    [Test]
    public async Task CloseSessionCommand_ShouldCloseTheSpecifiedTab_WithoutChangingTheActiveTab()
    {
        var closed = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var selected = _viewModel.SelectedSession;

        await _viewModel.CloseSessionCommand.ExecuteAsync(closed);

        Assert.That(_viewModel.SelectedSession, Is.SameAs(selected));
        Assert.That(_viewModel.Sessions, Is.EqualTo(new[] { selected }));
        Assert.That(_engine.Commands.OfType<CloseSession>().Single().Session, Is.EqualTo(closed.Id));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task CloseSessionCommand_ShouldHonorConfirmation_WhenTheTabIsRunning(bool confirmed)
    {
        await OpenAsync();
        await StartRunAsync();
        var running = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var selected = _viewModel.SelectedSession;
        _userInterface.Confirmation = confirmed;

        await _viewModel.CloseSessionCommand.ExecuteAsync(running);

        Assert.That(_userInterface.Confirmations.Single(), Does.Contain(running.Name));
        Assert.That(_viewModel.SelectedSession, Is.SameAs(selected));
        Assert.That(_viewModel.Sessions.Contains(running), Is.EqualTo(!confirmed));
        Assert.That(_engine.Commands.OfType<CloseSession>().Count(), Is.EqualTo(confirmed ? 1 : 0));
        Assert.That(running.IsRunning, Is.EqualTo(!confirmed));
    }

    [Test]
    public async Task CloseOtherSessionsCommand_ShouldConfirmOnce_AndPreserveTheNamedTab()
    {
        await OpenAsync();
        await StartRunAsync();
        var first = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        await StartRunAsync();
        var second = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var kept = _viewModel.SelectedSession;

        await _viewModel.CloseOtherSessionsCommand.ExecuteAsync(kept);

        Assert.That(_viewModel.Sessions, Is.EqualTo(new[] { kept }));
        Assert.That(_userInterface.Confirmations, Has.Count.EqualTo(1));
        Assert.That(_userInterface.Confirmations.Single(), Does.Contain(first.Name).And.Contain(second.Name));
        Assert.That(_engine.Commands.OfType<CloseSession>().Select(command => command.Session), Is.EqualTo(new[] { first.Id, second.Id }));
    }

    [Test]
    public async Task CloseSessionsToTheRightCommand_ShouldUseReorderedTabOrder()
    {
        var first = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var second = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var third = _viewModel.SelectedSession;
        _viewModel.MoveSession(0, 2);

        await _viewModel.CloseSessionsToTheRightCommand.ExecuteAsync(third);

        Assert.That(_viewModel.Sessions, Is.EqualTo(new[] { second, third }));
        Assert.That(_viewModel.SelectedSession, Is.SameAs(third));
        Assert.That(_engine.Commands.OfType<CloseSession>().Single().Session, Is.EqualTo(first.Id));
        Assert.That(_viewModel.CloseSessionsToTheRightCommand.CanExecute(third), Is.False);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void SwitchSession_ShouldWrapInDisplayOrder(bool forward)
    {
        var first = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        var last = _viewModel.SelectedSession;
        _viewModel.SelectedSession = forward ? last : first;

        (forward ? _viewModel.NextSession : _viewModel.PreviousSession).Command.Execute(null);

        Assert.That(_viewModel.SelectedSession, Is.SameAs(forward ? first : last));
    }

    [Test]
    public void MoveSession_ShouldKeepSelection()
    {
        var selected = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        _viewModel.SelectedSession = selected;

        _viewModel.MoveSession(0, 1);

        Assert.That(_viewModel.SelectedSession, Is.SameAs(selected));
        Assert.That(_viewModel.Sessions.Last(), Is.SameAs(selected));
    }

    [TestCase(" Nightly ", true, "Nightly")]
    [TestCase(" ", true, "Session 1")]
    [TestCase("Nightly", false, "Session 1")]
    public void RenameSessionCommand_ShouldCommitOrCancelWithoutChangingTheNameDuringEditing(string text, bool commit, string expected)
    {
        var session = _viewModel.SelectedSession;

        _viewModel.RenameSessionCommand.Execute(session);
        session.RenameText = text;
        Assert.That(session.Name, Is.EqualTo("Session 1"));

        if (commit)
        {
            session.CommitRename();
        }
        else
        {
            session.CancelRename();
        }

        Assert.That(session.Name, Is.EqualTo(expected));
        Assert.That(session.IsRenaming, Is.False);
    }

    [Test]
    public async Task DuplicateSessionCommand_ShouldCopyTheClickedSession_WithoutAllowingARunningSource()
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Failed));
        var source = _viewModel.SelectedSession;
        Assert.That(_viewModel.DuplicateSessionCommand.CanExecute(source), Is.False);
        await FinishRunAsync();
        source.Options = new SessionOptions { Configuration = "Release" };
        _viewModel.NewSession.Command.Execute(null);

        await _viewModel.DuplicateSessionCommand.ExecuteAsync(source);

        var copy = _viewModel.SelectedSession;
        Assert.That(_viewModel.Sessions[1], Is.SameAs(copy));
        Assert.That((copy.Name, copy.Options, copy.IsRunning), Is.EqualTo(("Session 1 (copy)", source.Options, false)));
        var command = _engine.Commands.OfType<DuplicateSession>().Single();
        Assert.That((command.Source, command.Target), Is.EqualTo((source.Id, copy.Id)));
        Assert.That(command.Tests, Is.EqualTo(new[] { new TestKey(_module, "A") }));
    }

    [Test]
    public async Task DuplicateSessionCommand_ShouldKeepAttachmentReferences_WhenTheSourceForgetsItsResults()
    {
        await OpenAsync();
        await StartRunAsync();
        var test = new TestKey(_module, "A");
        await UpdateAsync(("A", TestStatus.Passed));
        await RaiseAsync(new ArtifactProduced(Session, _module, "image.png", "Image", null, test));
        await FinishRunAsync();
        var source = _viewModel.SelectedSession;
        var node = _viewModel.Tree.Find(test)!;

        await _viewModel.DuplicateSessionCommand.ExecuteAsync(source);
        source.Remove([test]);

        Assert.That(_viewModel.SelectedSession.Attachments.Get(node).Single().Name, Is.EqualTo("Image"));
        Assert.That(source.Attachments.Get(node), Is.Empty);
    }

    [Test]
    public async Task RunAllInSessionCommand_ShouldSelectTheClickedTab_AndIgnoreTheGlobalSearch()
    {
        await OpenAsync();
        var target = _viewModel.SelectedSession;
        _viewModel.NewSession.Command.Execute(null);
        _viewModel.SearchText = "A";

        await _viewModel.RunAllInSessionCommand.ExecuteAsync(target);

        Assert.That(_viewModel.SelectedSession, Is.SameAs(target));
        Assert.That(_engine.Commands.OfType<StartRun>().Single(), Is.EqualTo(new StartRun(target.Id, TestSelection.All)));
    }

    [Test]
    public async Task CloseSession_ShouldKeepOneSession_WhenTheLastOneIsClosed()
    {
        await OpenAsync();
        var closed = _viewModel.SelectedSession;

        await ExecuteAsync(_viewModel.CloseSession);

        Assert.That(_viewModel.Sessions, Has.Count.EqualTo(1));
        Assert.That(_viewModel.SelectedSession, Is.Not.SameAs(closed));
        Assert.That(_engine.Commands.OfType<CloseSession>().Single().Session, Is.EqualTo(closed.Id));
    }

    [Test]
    public async Task RemoveFromSession_ShouldResetTheSelectedTests()
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Failed));
        await FinishRunAsync();
        _viewModel.SelectedNode = _viewModel.Tree.Find(new TestKey(_module, "A"));

        _viewModel.RemoveFromSession.Command.Execute(null);

        Assert.That(Status("A"), Is.EqualTo(TestStatus.NotRun));
    }

    private TestStatus? Status(string name)
    {
        return _viewModel.Tree.Find(new TestKey(_module, name))?.Status;
    }

    private async Task ShowFailureAsync(SourceLocation location)
    {
        await OpenAsync();
        await StartRunAsync();
        await UpdateAsync(("A", TestStatus.Failed));
        _viewModel.NextFailure.Command.Execute(null);
        var text = $"at Circle.A() in {location.File}:line {location.Line}";
        var details = new TestDetails(Describe("A"), TestStatus.Failed) { Message = "Broken", StackTrace = text };
        await RaiseAsync(new TestDetailsLoaded(Session, details, [new StackTraceLine(text, location), new StackTraceLine("at System.Lazy", null)], new SourceSnippet(location, 1, ["code"])));
    }

    private Task FinishRunAsync()
    {
        return RaiseAsync(new RunFinished(Session, RunId.New(), RunOutcome.Completed, TimeSpan.FromSeconds(1)));
    }

    private static Task ExecuteAsync(UserAction action)
    {
        return ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)action.Command).ExecuteAsync(null);
    }

    private static TestDescriptor Describe(string name)
    {
        return new TestDescriptor(new TestKey(_module, name), name) { Namespace = "Shapes", ClassName = "Circle", MethodName = name };
    }

    private IEnumerable<string> GetAvailable()
    {
        return new[] { _viewModel.Build, _viewModel.Refresh, _viewModel.RunAll, _viewModel.RunSelected, _viewModel.Repeat, _viewModel.Stop }
            .Where(action => action.Command.CanExecute(null))
            .Select(action => action.Label);
    }

    /// <summary>Sends events and waits until the view model has handled them. A log entry marks the end.</summary>
    private async Task RaiseAsync(params EngineEvent[] events)
    {
        var handled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _viewModel.Log.CollectionChanged += OnLogChanged;

        foreach (var engineEvent in events)
        {
            _engine.Raise(engineEvent);
        }

        _engine.Raise(new LogWritten(default, LogSeverity.Information, "Test", "End"));
        await handled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        _viewModel.Log.CollectionChanged -= OnLogChanged;

        void OnLogChanged(object? sender, NotifyCollectionChangedEventArgs change)
        {
            if (change.NewItems?.OfType<LogEntry>().Any(entry => entry.Source == "Test" && entry.Message == "End") is true)
            {
                handled.TrySetResult();
            }
        }
    }

    private async Task OpenAsync()
    {
        var module = new TestModule(_module, "Tests", TestPlatform.TestingPlatform, "tests.dll", null, "net10.0");
        await RaiseAsync(
            new WorkspaceChanged(["tests.slnx"], [new ModuleSnapshot(module, ModuleState.Ready, null)], WorkspaceActivity.Idle),
            new TestsDiscovered(_module, [Describe("A"), Describe("B")]));
    }

    private async Task StartRunAsync()
    {
        await ExecuteAsync(_viewModel.RunAll);
        await RaiseAsync(new RunStarted(Session, RunId.New()));
    }

    private Task UpdateAsync(params (string Name, TestStatus Status)[] updates)
    {
        return RaiseAsync(new TestsUpdated(Session, [.. updates.Select(update => new TestUpdate(new TestKey(_module, update.Name), update.Status, null, null))]));
    }

    private sealed class FakeEngine : IEngineConnection
    {
        private readonly Channel<EngineEvent> _events = Channel.CreateUnbounded<EngineEvent>();

        public ChannelReader<EngineEvent> Events => _events.Reader;

        public List<EngineCommand> Commands { get; } = [];

        public ValueTask SendAsync(EngineCommand command, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_events.Reader.Completion.IsCompleted, this);
            Commands.Add(command);
            return ValueTask.CompletedTask;
        }

        public void Raise(EngineEvent engineEvent)
        {
            _events.Writer.TryWrite(engineEvent);
        }

        public ValueTask DisposeAsync()
        {
            _events.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeSettings : ISettingsStore
    {
        public AppSettings Saved { get; set; } = new();

        public AppSettings Load()
        {
            return Saved;
        }

        public void Update(Func<AppSettings, AppSettings> change)
        {
            Saved = change(Saved);
        }
    }

    private sealed class FakeEditors : ICodeEditorLauncher
    {
        public List<(string Editor, SourceLocation Location)> Opened { get; } = [];

        public Task<IReadOnlyList<CodeEditor>> FindEditorsAsync()
        {
            return Task.FromResult<IReadOnlyList<CodeEditor>>([new CodeEditor("first", "First"), new CodeEditor("second", "Second")]);
        }

        public Task OpenAsync(string editor, SourceLocation location)
        {
            Opened.Add((editor, location));
            return location.Line > 0 ? Task.CompletedTask : throw new InvalidOperationException("Not installed");
        }
    }

    private sealed class FakeUserInterface : IUserInterface
    {
        private readonly Lock _thread = new();

        public IReadOnlyList<string> Files { get; set; } = [];

        public string? SessionFile { get; set; }

        public bool Confirmation { get; set; } = true;

        public List<string> Confirmations { get; } = [];

        public Task<bool> ConfirmAsync(string title, string message, string confirm)
        {
            Confirmations.Add(message);
            return Task.FromResult(Confirmation);
        }

        public bool IsBlocked { get; set; }

        public SemaphoreSlim Blocked { get; } = new(0);

        /// <summary>Does something while the thread of the user interface has no time for events.</summary>
        public void KeepBusy(Action action)
        {
            lock (_thread)
            {
                action();
            }
        }

        public Task InvokeAsync(Action action)
        {
            if (IsBlocked)
            {
                Blocked.Release();
                return Task.Delay(Timeout.Infinite);
            }

            lock (_thread)
            {
                action();
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<string>> PickFilesAsync()
        {
            return Task.FromResult(Files);
        }

        public Task<string?> PickSessionFileAsync(string name)
        {
            return Task.FromResult(SessionFile);
        }

        public Task OpenUriAsync(Uri uri)
        {
            return Task.CompletedTask;
        }

        public List<string> OpenedFiles { get; } = [];

        public Task OpenFileAsync(string path)
        {
            OpenedFiles.Add(path);
            return Task.CompletedTask;
        }

        public string? Copied { get; private set; }

        public AppTheme Theme { get; private set; }

        public Task CopyAsync(string text)
        {
            Copied = text;
            return Task.CompletedTask;
        }

        public void ApplyTheme(AppTheme theme)
        {
            Theme = theme;
        }

        public void Close()
        {
        }
    }
}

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
    private MainViewModel _viewModel = null!;

    private SessionId Session => _engine.Commands.OfType<StartRun>().Last().Session;

    [SetUp]
    public void CreateViewModel()
    {
        _engine = new FakeEngine();
        _userInterface = new FakeUserInterface();
        _viewModel = new MainViewModel(_engine, _userInterface, TimeProvider.System);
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
        await RaiseAsync(new TestDetailsLoaded(Session, new TestDetails(Describe("A"), TestStatus.Failed) { Message = "Broken" }));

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
            handled.TrySetResult();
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

    private sealed class FakeUserInterface : IUserInterface
    {
        private readonly Lock _thread = new();

        public IReadOnlyList<string> Files { get; set; } = [];

        public bool IsBlocked { get; set; }

        public SemaphoreSlim Blocked { get; } = new(0);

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

        public Task OpenUriAsync(Uri uri)
        {
            return Task.CompletedTask;
        }

        public Task ShowAboutAsync()
        {
            return Task.CompletedTask;
        }

        public void Close()
        {
        }
    }
}

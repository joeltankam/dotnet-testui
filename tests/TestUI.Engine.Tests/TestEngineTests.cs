using TestUI.Contracts;
using TestUI.Engine.Sessions;

namespace TestUI.Engine.Tests;

[TestFixture(TestOf = typeof(TestEngine))]
internal sealed class TestEngineTests
{
    [Test]
    public async Task Launch_ShouldBuildDiscoverAndRun_WhenArgumentsAreValid()
    {
        await using var harness = new EngineHarness(new ScriptedBackend("Fake", "A", "B")) { Options = TestOptions.Default };
        var tests = harness.AddModule("Tests");

        await harness.LaunchAsync();
        var finished = await harness.WaitForAsync<RunFinished>();

        Assert.That(harness.BuildCount, Is.EqualTo(1));
        Assert.That(finished.Outcome, Is.EqualTo(RunOutcome.Completed));
        Assert.That(harness.Events.OfType<TestsDiscovered>().Single().Tests, Has.Count.EqualTo(2));
        Assert.That(harness.Statuses, Is.EquivalentTo(new Dictionary<TestKey, TestStatus>
        {
            [new TestKey(tests.Key, "A")] = TestStatus.Passed,
            [new TestKey(tests.Key, "B")] = TestStatus.Passed,
        }));
    }

    [Test]
    public async Task Launch_ShouldNotRun_WhenTheBuildFails()
    {
        var backend = new ScriptedBackend("Fake", "A");
        await using var harness = new EngineHarness(backend) { Options = TestOptions.Default, BuildSucceeds = false };
        harness.AddModule("Tests");

        await harness.LaunchAsync();
        await harness.WaitForIdleAsync();

        Assert.That(backend.Requests, Is.Empty);
        Assert.That(harness.Events.OfType<RunStarted>(), Is.Empty);
    }

    [Test]
    public async Task Launch_ShouldNotMarkTestsAsPending_WhenAFilterApplies()
    {
        var backend = new ScriptedBackend("Fake", "A", "B")
        {
            OnRun = async (request, sink, _) => await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "A"), TestStatus.Passed),
        };
        await using var harness = new EngineHarness(backend);
        harness.Options = harness.Options with { FilterArguments = ["--filter", "A"] };
        harness.AddModule("Tests");

        await harness.LaunchAsync();
        await harness.WaitForAsync<RunFinished>();

        Assert.That(backend.Requests.Single().ApplyFilters, Is.True);
        Assert.That(harness.Statuses.Select(status => (status.Key.Uid, status.Value)), Is.EqualTo(new[] { ("A", TestStatus.Passed) }));
    }

    [Test]
    public async Task Launch_ShouldNotTouchOtherSources_WhenTheWindowIsReused()
    {
        var backend = new ScriptedBackend("Fake", "A");
        await using var harness = new EngineHarness(backend) { Options = TestOptions.Default };
        harness.AddModule("First", "first.sln");
        harness.AddModule("Second", "second.sln");
        await harness.LaunchAsync("first.sln");
        await harness.WaitForAsync<RunFinished>();
        harness.Options = TestOptions.Default with { FilterArguments = ["--filter", "A"] };

        await harness.LaunchAsync("second.sln");
        await harness.WaitForAsync<RunFinished>();
        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(harness.BuildCount, Is.EqualTo(2));
        Assert.That(backend.Requests.Take(2).Select(request => (request.Module.Name, request.ApplyFilters)), Is.EqualTo(new[] { ("First", false), ("Second", true) }));
        Assert.That(backend.Requests.Skip(2).Single(request => request.Module.Name == "First").Options.HasFilter, Is.False);
    }

    [Test]
    public async Task StartRun_ShouldRunOnlyTheSelection_WhenTestsAreSelected()
    {
        var backend = new ScriptedBackend("Fake", "A", "B", "C");
        await using var harness = await OpenAsync(backend);

        await harness.SendAsync(new StartRun(harness.Session, new TestSelection([], [new TestKey(harness.Modules[0].Key, "B")])));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(backend.Requests.Single().Tests!.Single().DisplayName, Is.EqualTo("B"));
        Assert.That(harness.Statuses, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task DuplicateSession_ShouldCopyRetainedResultsAndOptions_IndependentlyOfTheOriginal()
    {
        var output = new string('x', ResultStore.LargeOutputLength + 1);
        var backend = new ScriptedBackend("Fake", "A", "B")
        {
            OnRun = async (request, sink, _) =>
            {
                foreach (var test in request.Tests ?? [])
                {
                    await ScriptedBackend.ReportAsync(sink, test, TestStatus.Passed, output);
                }
            },
        };
        await using var harness = await OpenAsync(backend);
        var test = new TestKey(harness.Modules[0].Key, "A");
        var options = new SessionOptions { Configuration = "Release" };
        await harness.SendAsync(new SetSessionOptions(harness.Session, options));
        await harness.SendAsync(new StartRun(harness.Session, new TestSelection([], [test])));
        await harness.WaitForAsync<RunFinished>();
        var copy = SessionId.New();

        await harness.SendAsync(new DuplicateSession(harness.Session, copy, [test]));
        await harness.SendAsync(new CloseSession(harness.Session));
        await harness.WaitForAsync<SessionClosed>();
        var update = harness.Events.OfType<TestsUpdated>().FirstOrDefault(updated => updated.Session == copy)
            ?? await harness.WaitForAsync<TestsUpdated>(updated => updated.Session == copy);
        await harness.SendAsync(new LoadTestDetails(copy, test));
        var details = await harness.WaitForAsync<TestDetailsLoaded>();
        await harness.SendAsync(new RepeatRun(copy));
        await harness.WaitForAsync<RunFinished>(finished => finished.Session == copy);

        Assert.That(update.Updates.Select(result => (result.Test, result.Status)), Is.EqualTo(new[] { (test, TestStatus.Passed) }));
        Assert.That(details.Details.StandardOutput, Is.EqualTo(output));
        Assert.That(backend.Requests.Last().Options.ProjectProperties["Configuration"], Is.EqualTo("Release"));
        Assert.That(backend.Requests.Last().Tests!.Single().Key, Is.EqualTo(test));
    }

    [Test]
    public async Task DuplicateSession_ShouldNotRestoreResultsRemovedFromTheSource()
    {
        await using var harness = await OpenAsync(new ScriptedBackend("Fake", "A", "B"));
        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();
        var copy = SessionId.New();
        var retained = new TestKey(harness.Modules[0].Key, "B");

        await harness.SendAsync(new DuplicateSession(harness.Session, copy, [retained]));
        var update = await harness.WaitForAsync<TestsUpdated>(updated => updated.Session == copy);

        Assert.That(update.Updates.Select(result => result.Test), Is.EqualTo(new[] { retained }));
    }

    [Test]
    public async Task ImportResults_ShouldRestoreASavedSession()
    {
        await using var harness = new EngineHarness(new ScriptedBackend("Fake", "A"));
        var tests = harness.AddModule("Tests");
        await harness.SendAsync(new OpenSources(["tests.sln"]));
        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();
        var folder = Directory.CreateTempSubdirectory("testui-tests-").FullName;
        var file = Path.Combine(folder, "saved.testuisession");
        var options = new SessionOptions { Configuration = "Release" };

        try
        {
            await harness.SendAsync(new SaveSession(harness.Session, file, "Saved", options));
            await WaitForFileAsync(file);
            var restored = SessionId.New();
            await harness.SendAsync(new ImportResults(restored, file));
            var updated = await harness.WaitForAsync<TestsUpdated>(update => update.Session == restored);

            Assert.That(harness.Events.OfType<SessionRestored>().Single(), Is.EqualTo(new SessionRestored(restored, "Saved", options)));
            Assert.That(updated.Updates.Select(update => (update.Test, update.Status)), Is.EqualTo(new[] { (new TestKey(tests.Key, "A"), TestStatus.Passed) }));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Test]
    public async Task StartRun_ShouldApplyTheOptionsOfTheSession()
    {
        var backend = new ScriptedBackend("Fake", "A");
        await using var harness = new EngineHarness(backend);
        harness.AddModule("Modern", framework: "net10.0");
        var legacy = harness.AddModule("Legacy", framework: "net8.0");
        await harness.SendAsync(new OpenSources(["tests.sln"]));
        await harness.WaitForIdleAsync();

        await harness.SendAsync(new SetSessionOptions(harness.Session, new SessionOptions { Configuration = "Release", TargetFramework = "net8.0", BuildBeforeRun = true }));
        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();

        var request = backend.Requests.Single();
        Assert.That(request.Module.Key, Is.EqualTo(legacy.Key));
        Assert.That(request.Options.BuildArguments, Is.EqualTo(new[] { "--configuration", "Release" }));
        Assert.That(request.Options.ProjectProperties["Configuration"], Is.EqualTo("Release"));
        Assert.That(harness.BuildCount, Is.EqualTo(1));
    }

    [Test]
    public async Task RepeatRun_ShouldRunTheSameSelection_WhenARunHasEnded()
    {
        var backend = new ScriptedBackend("Fake", "A", "B");
        await using var harness = await OpenAsync(backend);
        await harness.SendAsync(new StartRun(harness.Session, new TestSelection([], [new TestKey(harness.Modules[0].Key, "B")])));
        await harness.WaitForAsync<RunFinished>();

        await harness.SendAsync(new RepeatRun(harness.Session));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(backend.Requests, Has.Count.EqualTo(2));
        Assert.That(backend.Requests[1].Tests!.Single().DisplayName, Is.EqualTo("B"));
    }

    [Test]
    public async Task StopRun_ShouldAbortUnfinishedTests_WhenSentRightAfterTheStart()
    {
        var backend = new ScriptedBackend("Fake", "A", "B")
        {
            OnRun = async (request, sink, cancellation) =>
            {
                await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "A"), TestStatus.Running);
                await Task.Delay(Timeout.Infinite, cancellation.Stop);
            },
        };
        await using var harness = await OpenAsync(backend);

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunStarted>();
        await harness.SendAsync(new StopRun(harness.Session, Force: false));
        var finished = await harness.WaitForAsync<RunFinished>();

        Assert.That(finished.Outcome, Is.EqualTo(RunOutcome.Stopped));
        Assert.That(harness.Statuses.Values, Is.All.EqualTo(TestStatus.Aborted));
    }

    [Test]
    public async Task StartRun_ShouldFinishTheOtherModules_WhenATestProcessCrashes()
    {
        var backend = new ScriptedBackend("Fake", "A", "B")
        {
            OnRun = async (request, sink, _) =>
            {
                await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "A"), TestStatus.Passed);

                if (request.Module.Name == "Crashing")
                {
                    throw new TestProcessException("The process crashed.");
                }

                await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "B"), TestStatus.Passed);
            },
        };
        await using var harness = await OpenAsync(backend, "Crashing", "Healthy");

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        var finished = await harness.WaitForAsync<RunFinished>();

        Assert.That(finished.Outcome, Is.EqualTo(RunOutcome.Failed));
        Assert.That(harness.Statuses[new TestKey(new ModuleKey("Crashing"), "A")], Is.EqualTo(TestStatus.Passed));
        Assert.That(harness.Statuses[new TestKey(new ModuleKey("Crashing"), "B")], Is.EqualTo(TestStatus.Aborted));
        Assert.That(harness.Statuses[new TestKey(new ModuleKey("Healthy"), "B")], Is.EqualTo(TestStatus.Passed));
    }

    [Test]
    public async Task StartRun_ShouldKeepTheFailure_WhenATestReportsSeveralResults()
    {
        var backend = new ScriptedBackend("Fake", "A")
        {
            OnRun = async (request, sink, _) =>
            {
                foreach (var status in new[] { TestStatus.Passed, TestStatus.Failed, TestStatus.Passed })
                {
                    await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "A"), status, output: $"{status}");
                }
            },
        };
        await using var harness = await OpenAsync(backend);

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();
        await harness.SendAsync(new LoadTestDetails(harness.Session, new TestKey(harness.Modules[0].Key, "A")));
        var loaded = await harness.WaitForAsync<TestDetailsLoaded>();

        Assert.That(harness.Statuses.Values, Is.EqualTo(new[] { TestStatus.Failed }));
        Assert.That(loaded.Details.StandardOutput, Is.EqualTo("Failed"));
    }

    [Test]
    public async Task StartRun_ShouldRunASelectedTest_WhenItWasNotDiscovered()
    {
        var backend = new ScriptedBackend("Fake", "A");
        await using var harness = await OpenAsync(backend);

        await harness.SendAsync(new StartRun(harness.Session, new TestSelection([], [new TestKey(harness.Modules[0].Key, "New")])));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(backend.Requests.Single().Tests!.Single().Key.Uid, Is.EqualTo("New"));
    }

    [Test]
    public async Task StartRun_ShouldDescribeTestsAgain_InEveryRun()
    {
        await using var harness = await OpenAsync(new ScriptedBackend("Fake", "A"));
        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();
        harness.Events.Clear();

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(harness.Events.OfType<TestsUpdated>().SelectMany(updated => updated.Updates).First().Descriptor, Is.Not.Null);
    }

    [Test]
    public async Task OpenSources_ShouldFinishTheOtherModules_WhenABackendFailsUnexpectedly()
    {
        var backend = new ScriptedBackend("Fake", "A") { OnDiscover = testModule => testModule.Name == "Broken" ? throw new FormatException("Unexpected.") : Task.CompletedTask };
        await using var harness = await OpenAsync(backend, "Broken", "Healthy");

        var states = harness.Events.OfType<WorkspaceChanged>().Last().Modules.ToDictionary(snapshot => snapshot.Module.Name, snapshot => snapshot.State);

        Assert.That(states["Broken"], Is.EqualTo(ModuleState.Failed));
        Assert.That(states["Healthy"], Is.EqualTo(ModuleState.Ready));
    }

    [Test]
    public async Task StartRun_ShouldReportInconclusive_WhenATestIsNeverReported()
    {
        await using var harness = await OpenAsync(new ScriptedBackend("Fake", "A") { OnRun = (_, _, _) => Task.CompletedTask });

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(harness.Statuses.Values, Is.EqualTo(new[] { TestStatus.Inconclusive }));
    }

    [Test]
    public async Task StartRun_ShouldUseTheNextBackend_WhenTheFirstIsNotAvailable()
    {
        var unsupported = new ScriptedBackend("Unsupported") { UnsupportedReason = "No project." };
        var broken = new ScriptedBackend("Broken", "A") { OnRun = (_, _, _) => throw new BackendUnavailableException("Cannot connect.") };
        var working = new ScriptedBackend("Working", "A");
        await using var harness = await OpenAsync([unsupported, broken, working]);

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(unsupported.Requests, Is.Empty);
        Assert.That(working.Requests, Has.Count.EqualTo(1));
        Assert.That(harness.Events.OfType<LogWritten>().Select(log => log.Message), Has.One.Contains("Cannot connect."));
    }

    [Test]
    public async Task StartRun_ShouldMergeUpdates_WhenManyTestsReportQuickly()
    {
        var names = Enumerable.Range(0, 10_000).Select(index => $"T{index}").ToArray();
        await using var harness = await OpenAsync(new ScriptedBackend("Fake", names));

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();

        // Each test changes three times: pending, running, passed.
        Assert.That(harness.Statuses.Values, Has.Exactly(10_000).EqualTo(TestStatus.Passed));
        Assert.That(harness.Events.OfType<TestsUpdated>().Count(), Is.LessThan(100));
        Assert.That(harness.Events.OfType<TestsUpdated>().SelectMany(updated => updated.Updates).Count(update => update.Descriptor is not null), Is.EqualTo(10_000));
    }

    [Test]
    public async Task LoadTestDetails_ShouldReturnTheWholeOutput_WhenItIsLarge()
    {
        var output = new string('x', ResultStore.LargeOutputLength + 1);
        var backend = new ScriptedBackend("Fake", "A")
        {
            OnRun = async (request, sink, _) => await ScriptedBackend.ReportAsync(sink, request.Tests?[0] ?? ScriptedBackend.Describe(request.Module, "A"), TestStatus.Passed, output),
        };
        await using var harness = await OpenAsync(backend);
        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.WaitForAsync<RunFinished>();

        await harness.SendAsync(new LoadTestDetails(harness.Session, new TestKey(harness.Modules[0].Key, "A")));
        var loaded = await harness.WaitForAsync<TestDetailsLoaded>();

        Assert.That(loaded.Details.StandardOutput, Is.EqualTo(output));
    }

    [Test]
    public async Task StartRun_ShouldRunSessionsIndependently_WhenTwoRunAtTheSameTime()
    {
        var bothStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        var backend = new ScriptedBackend("Fake", "A")
        {
            OnRun = async (request, sink, _) =>
            {
                if (Interlocked.Increment(ref started) == 2)
                {
                    bothStarted.SetResult();
                }

                await bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
                await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "A"), TestStatus.Passed);
            },
        };
        await using var harness = await OpenAsync(backend);
        var other = SessionId.New();

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await harness.SendAsync(new StartRun(other, TestSelection.All));
        var first = await harness.WaitForAsync<RunFinished>();
        var second = await harness.WaitForAsync<RunFinished>();

        Assert.That(new[] { first.Session, second.Session }, Is.EquivalentTo(new[] { harness.Session, other }));
        Assert.That(new[] { first.Outcome, second.Outcome }, Is.All.EqualTo(RunOutcome.Completed));
    }

    [Test]
    public async Task DisposeAsync_ShouldKillTheRun_WhenTestsAreRunning()
    {
        var killed = false;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var backend = new ScriptedBackend("Fake", "A")
        {
            OnRun = async (_, _, cancellation) =>
            {
                using var registration = cancellation.Kill.Register(() => killed = true);
                started.SetResult();
                await Task.Delay(Timeout.Infinite, cancellation.Kill);
            },
        };
        var harness = await OpenAsync(backend);
        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All));
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await harness.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.That(killed, Is.True);
    }

    [Test]
    public async Task StartRun_ShouldStartOver_WhenItRunsUntilAFailure()
    {
        var runs = 0;
        var backend = new ScriptedBackend("Fake", "A")
        {
            OnRun = async (request, sink, _) =>
                await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "A"), ++runs == 3 ? TestStatus.Failed : TestStatus.Passed),
        };
        await using var harness = await OpenAsync(backend);

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All, UntilFailure: true));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(runs, Is.EqualTo(3));
        Assert.That(harness.Events.OfType<RunStarted>().Count(), Is.EqualTo(1));
        Assert.That(harness.Events.OfType<RunRepeated>().Select(repeated => repeated.Iteration), Is.EqualTo(new[] { 2, 3 }));
        Assert.That(harness.Statuses.Values, Is.EqualTo(new[] { TestStatus.Failed }));
    }

    [Test]
    public async Task StartRun_ShouldStopRepeating_WhenATestHasNoResult()
    {
        var backend = new ScriptedBackend("Fake", "A", "B")
        {
            OnRun = async (request, sink, _) => await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "A"), TestStatus.Passed),
        };
        await using var harness = await OpenAsync(backend);

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All, UntilFailure: true));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(backend.Requests, Has.Count.EqualTo(1));
        Assert.That(harness.Statuses.Values, Does.Contain(TestStatus.Inconclusive));
    }

    [Test]
    public async Task StartRun_ShouldStopRepeating_WhenEveryTestIsSkipped()
    {
        var backend = new ScriptedBackend("Fake", "A")
        {
            OnRun = async (request, sink, _) => await ScriptedBackend.ReportAsync(sink, ScriptedBackend.Describe(request.Module, "A"), TestStatus.Skipped),
        };
        await using var harness = await OpenAsync(backend);

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All, UntilFailure: true));
        await harness.WaitForAsync<RunFinished>();

        Assert.That(backend.Requests, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task StopRun_ShouldEndARunUntilFailure()
    {
        await using var harness = await OpenAsync(new ScriptedBackend("Fake", "A"));

        await harness.SendAsync(new StartRun(harness.Session, TestSelection.All, UntilFailure: true));
        await harness.WaitForAsync<RunRepeated>(repeated => repeated.Iteration == 5);
        await harness.SendAsync(new StopRun(harness.Session, Force: false));

        Assert.That((await harness.WaitForAsync<RunFinished>()).Outcome, Is.EqualTo(RunOutcome.Stopped));
    }

    [Test]
    public async Task CloseSources_ShouldForgetTheTests()
    {
        var backend = new ScriptedBackend("Fake", "A");
        await using var harness = await OpenAsync(backend);

        await harness.SendAsync(new CloseSources());
        var closed = await harness.WaitForAsync<WorkspaceChanged>(changed => changed.Sources.Count == 0);

        Assert.That(closed.Modules, Is.Empty);
    }

    private static Task<EngineHarness> OpenAsync(ITestBackend backend, params string[] modules)
    {
        return OpenAsync([backend], modules);
    }

    private static async Task<EngineHarness> OpenAsync(ITestBackend[] backends, params string[] modules)
    {
        var harness = new EngineHarness(backends);

        foreach (var name in modules.DefaultIfEmpty("Tests"))
        {
            harness.AddModule(name);
        }

        await harness.SendAsync(new OpenSources(["tests.sln"]));
        await harness.WaitForIdleAsync();

        return harness;
    }

    /// <summary>Waits until the session has written a whole file.</summary>
    private static async Task WaitForFileAsync(string path)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        while (true)
        {
            try
            {
                await SessionFile.ReadAsync(path, timeout.Token);
                return;
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException)
            {
                await Task.Delay(20, timeout.Token);
            }
        }
    }
}

using System.Threading.Channels;

using TestUI.Contracts;
using TestUI.Engine.Workspaces;

namespace TestUI.Engine.Sessions;

/// <summary>
/// A set of results and at most one run at a time. All state belongs to one loop, which reads messages from a
/// bounded channel: when it is busy, backends wait.
/// </summary>
internal sealed class Session : IAsyncDisposable
{
    internal static readonly TimeSpan _updateInterval = TimeSpan.FromMilliseconds(100);

    private const int MailboxCapacity = 4096;
    private const int MaxUpdatesPerEvent = 2000;

    private readonly Channel<object> _mailbox = Channel.CreateBounded<object>(new BoundedChannelOptions(MailboxCapacity) { SingleReader = true });
    private readonly SessionId _id;
    private readonly BackendSelector _backends;
    private readonly EventStream _events;
    private readonly TimeProvider _timeProvider;
    private readonly CancellationTokenSource _closing;
    private readonly ResultStore _results = new();
    private readonly Dictionary<TestKey, TestStatus> _statuses = [];
    private readonly Dictionary<TestKey, TestUpdate> _changes = [];
    private readonly Task _loop;
    private long _lastFlush;
    private ActiveRun? _run;

    public Session(SessionId id, BackendSelector backends, EventStream events, TimeProvider timeProvider, CancellationToken shutdown)
    {
        _id = id;
        _backends = backends;
        _events = events;
        _timeProvider = timeProvider;
        _closing = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
        _loop = Task.Run(ProcessAsync, CancellationToken.None);
    }

    public SessionId Id => _id;

    public ValueTask StartAsync(RunPlan plan, CancellationToken cancellationToken)
    {
        return _mailbox.Writer.WriteAsync(plan, cancellationToken);
    }

    /// <summary>Adds results that were not produced by a run, such as those of a results file.</summary>
    public ValueTask ImportAsync(IReadOnlyList<TestDetails> results, CancellationToken cancellationToken)
    {
        return _mailbox.Writer.WriteAsync(new Imported(results), cancellationToken);
    }

    /// <summary>Writes the results to a session file, which receives them.</summary>
    public ValueTask SaveAsync(string path, SessionFile file, CancellationToken cancellationToken)
    {
        return _mailbox.Writer.WriteAsync(new Saving(path, file), cancellationToken);
    }

    /// <summary>Copies results on the owning loop, including output stored in temporary files.</summary>
    public async Task CopyToAsync(Session target, IReadOnlyList<TestKey> tests, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await _mailbox.Writer.WriteAsync(new Copying(target, tests, completion), cancellationToken).ConfigureAwait(false);
        await completion.Task.WaitAsync(cancellationToken).WaitAsync(_closing.Token).ConfigureAwait(false);
    }

    public ValueTask LoadDetailsAsync(TestKey test, CancellationToken cancellationToken)
    {
        return _mailbox.Writer.WriteAsync(new DetailsRequest(test), cancellationToken);
    }

    /// <summary>Stops the current run. It does not wait in the mailbox, which can be full of results.</summary>
    public async Task StopAsync(bool force)
    {
        if (Volatile.Read(ref _run) is { } run)
        {
            await run.CancelAsync(force).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        // Stop after the end of the loop: until then, it can still start a run that nobody would stop.
        await _closing.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);
        _mailbox.Writer.TryComplete();
        await StopAsync(force: true).ConfigureAwait(false);

        if (_run is not null)
        {
            await _run.Execution.ConfigureAwait(false);
            _run.Dispose();
        }

        _results.Dispose();
        _closing.Dispose();
    }

    private async Task ProcessAsync()
    {
        var reader = _mailbox.Reader;
        Task<bool>? arrival = null;

        try
        {
            while (true)
            {
                while (reader.TryRead(out var message))
                {
                    try
                    {
                        await HandleAsync(message).ConfigureAwait(false);
                    }
                    catch (IOException exception)
                    {
                        // Only storing or reading a large output touches the disk. Losing it must not end the session.
                        await _events.WriteAsync(LogSeverity.Error, "Results", exception.Message, _closing.Token).ConfigureAwait(false);
                    }

                    if (_changes.Count > 0 && _timeProvider.GetElapsedTime(_lastFlush) >= _updateInterval)
                    {
                        await FlushAsync().ConfigureAwait(false);
                    }
                }

                arrival ??= reader.WaitToReadAsync(_closing.Token).AsTask();

                if (_changes.Count == 0)
                {
                    await arrival.ConfigureAwait(false);
                    arrival = null;
                    continue;
                }

                var remaining = _updateInterval - _timeProvider.GetElapsedTime(_lastFlush);

                if (remaining <= TimeSpan.Zero)
                {
                    await FlushAsync().ConfigureAwait(false);
                    continue;
                }

                await Task.WhenAny(arrival, Task.Delay(remaining, _timeProvider, _closing.Token)).ConfigureAwait(false);

                if (arrival.IsCompleted)
                {
                    await arrival.ConfigureAwait(false);
                    arrival = null;
                }
            }
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested)
        {
        }
    }

    private async Task HandleAsync(object message)
    {
        switch (message)
        {
            case RunPlan plan:
                await BeginRunAsync(plan).ConfigureAwait(false);
                break;
            case TestReported reported:
                await ApplyAsync(reported.Details).ConfigureAwait(false);
                break;
            case TestProcessStarted started:
                await _events.PublishAsync(new ModuleRunStarted(_id, started.Module, started.Backend, started.ProcessId), _closing.Token).ConfigureAwait(false);
                break;
            case FileProduced file:
                await _events.PublishAsync(new ArtifactProduced(_id, file.Module, file.Path, file.Name, file.Kind, file.Test), _closing.Token).ConfigureAwait(false);
                break;
            case BackendMessage text:
                await _events.WriteAsync(text.Severity, _run?.GetModuleName(text.Module) ?? text.Module.Value, text.Text, _closing.Token).ConfigureAwait(false);
                break;
            case ModuleEnded ended:
                await EndModuleAsync(ended).ConfigureAwait(false);
                break;
            case RunEnded:
                await EndRunAsync().ConfigureAwait(false);
                break;
            case Imported imported:
                foreach (var result in imported.Results)
                {
                    await _results.SetAsync(result, _closing.Token).ConfigureAwait(false);
                    SetStatus(result.Test, result.Status, result.Duration);
                }

                break;
            case Saving saving:
                await SaveAsync(saving).ConfigureAwait(false);
                break;
            case Copying copying:
                try
                {
                    var retained = copying.Tests.ToHashSet();
                    var results = await _results.GetAllAsync(_closing.Token).ConfigureAwait(false);
                    await copying.Target.ImportAsync([.. results.Where(result => retained.Contains(result.Test.Key))], _closing.Token).ConfigureAwait(false);
                    copying.Completion.SetResult();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OperationCanceledException)
                {
                    copying.Completion.TrySetException(exception);
                }

                break;
            case DetailsRequest request:
                if (await _results.GetAsync(request.Test, _closing.Token).ConfigureAwait(false) is { } details)
                {
                    var stackTrace = SourceReader.ReadStackTrace(details.StackTrace);
                    var source = await SourceReader.ReadSnippetAsync(details.Test, stackTrace, _closing.Token).ConfigureAwait(false);
                    await _events.PublishAsync(new TestDetailsLoaded(_id, AssertionMessage.AddComparison(details), stackTrace, source), _closing.Token).ConfigureAwait(false);
                }

                break;
            default:
                throw new InvalidOperationException($"Unexpected message {message.GetType()}.");
        }
    }

    private async Task SaveAsync(Saving saving)
    {
        try
        {
            var file = saving.File with { Results = await _results.GetAllAsync(_closing.Token).ConfigureAwait(false) };
            await SessionFile.WriteAsync(saving.Path, file, _closing.Token).ConfigureAwait(false);
            await _events.WriteAsync(LogSeverity.Information, "Session", $"Saved to {saving.Path}.", _closing.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            await _events.WriteAsync(LogSeverity.Error, "Session", exception.Message, _closing.Token).ConfigureAwait(false);
        }
    }

    private static bool IsFiltered(RunPlan plan, ModuleWork work)
    {
        return plan.ApplyFilters && work.Options.HasFilter;
    }

    private async Task BeginRunAsync(RunPlan plan)
    {
        if (_run is not null)
        {
            await _events.WriteAsync(LogSeverity.Warning, "Run", "A run is already in progress.", _closing.Token).ConfigureAwait(false);
            return;
        }

        // Visible to StopAsync before anyone hears that the run started.
        var run = new ActiveRun(RunId.New(), plan, _timeProvider.GetTimestamp());
        Volatile.Write(ref _run, run);

        // The user interface may have forgotten tests since the last run, so they are described again.
        _statuses.Clear();
        await _events.PublishAsync(new RunStarted(_id, run.Id), _closing.Token).ConfigureAwait(false);
        BeginIteration(run);
    }

    private void BeginIteration(ActiveRun run)
    {
        var plan = run.Plan;

        // With a filter, the tests that will run are not known in advance.
        foreach (var test in plan.Modules.Where(work => !IsFiltered(plan, work)).SelectMany(work => work.Tests))
        {
            SetStatus(test, TestStatus.Pending, duration: null);
            run.Track(test);
        }

        run.Execution = Task.Run(() => ExecuteAsync(run), CancellationToken.None);
    }

    private async Task ExecuteAsync(ActiveRun run)
    {
        var limit = new ParallelOptions { MaxDegreeOfParallelism = run.Plan.Modules.Min(work => work.Options.MaxParallelModules) ?? Environment.ProcessorCount };

        try
        {
            await Parallel.ForEachAsync(run.Plan.Modules, limit, async (work, _) =>
            {
                var error = await ExecuteModuleAsync(run, work).ConfigureAwait(false);
                await _mailbox.Writer.WriteAsync(new ModuleEnded(work.Module, error), _closing.Token).ConfigureAwait(false);
            }).ConfigureAwait(false);

            await _mailbox.Writer.WriteAsync(new RunEnded(), _closing.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ChannelClosedException && _closing.IsCancellationRequested)
        {
        }
    }

    private async Task<string?> ExecuteModuleAsync(ActiveRun run, ModuleWork work)
    {
        var request = new BackendRunRequest(
            work.Module,
            work.Options,
            work.IsWholeModule ? null : work.Tests,
            IsFiltered(run.Plan, work));

        try
        {
            run.Cancellation.Stop.ThrowIfCancellationRequested();
            await _backends.InvokeAsync(
                work.Module,
                work.Options,
                backend => backend.RunAsync(request, new MailboxSink(_mailbox.Writer), run.Cancellation),
                _closing.Token).ConfigureAwait(false);

            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception exception)
        {
            // Whatever a backend throws, the other modules and the session must continue.
            return exception.Message;
        }
    }

    private async Task ApplyAsync(TestDetails details)
    {
        if (details.Status is not (TestStatus.NotRun or TestStatus.Pending or TestStatus.Running))
        {
            // One test can report several results, for example one per data row. A success must not hide a failure.
            if (_run?.TryFinish(details.Test, details.Status) is false)
            {
                return;
            }

            await _results.SetAsync(details, _closing.Token).ConfigureAwait(false);
        }
        else
        {
            _run?.Track(details.Test);
        }

        SetStatus(details.Test, details.Status, details.Duration);
    }

    private void SetStatus(TestDescriptor test, TestStatus status, TimeSpan? duration)
    {
        var isNew = _statuses.TryAdd(test.Key, status);
        _statuses[test.Key] = status;
        var descriptor = isNew ? test : _changes.GetValueOrDefault(test.Key)?.Descriptor;
        _changes[test.Key] = new TestUpdate(test.Key, status, duration, descriptor);
    }

    private async Task EndModuleAsync(ModuleEnded ended)
    {
        if (_run is not { } run)
        {
            return;
        }

        if (ended.Error is not null)
        {
            run.HasFailedModule = true;
            await _events.WriteAsync(LogSeverity.Error, ended.Module.Name, ended.Error, _closing.Token).ConfigureAwait(false);
        }

        var interrupted = ended.Error is not null || run.Cancellation.Stop.IsCancellationRequested;

        foreach (var test in run.TakeUnfinished(ended.Module.Key))
        {
            var status = interrupted || _statuses[test.Key] is TestStatus.Running ? TestStatus.Aborted : TestStatus.Inconclusive;
            run.TryFinish(test, status);
            await _results.SetAsync(new TestDetails(test, status) { Message = ended.Error }, _closing.Token).ConfigureAwait(false);
            SetStatus(test, status, duration: null);
        }
    }

    private async Task EndRunAsync()
    {
        if (_run is not { } run)
        {
            return;
        }

        await FlushAsync().ConfigureAwait(false);

        if (run.TryRepeat())
        {
            await _events.PublishAsync(new RunRepeated(_id, run.Id, run.Iteration), _closing.Token).ConfigureAwait(false);
            BeginIteration(run);
            return;
        }

        var outcome = run switch
        {
            { Cancellation.Stop.IsCancellationRequested: true } => RunOutcome.Stopped,
            { HasFailedModule: true } => RunOutcome.Failed,
            _ => RunOutcome.Completed,
        };

        // The run is over before anyone hears about it, so a new one can start at once.
        Volatile.Write(ref _run, null);
        run.Dispose();
        await _events.PublishAsync(new RunFinished(_id, run.Id, outcome, _timeProvider.GetElapsedTime(run.StartedAt)), _closing.Token).ConfigureAwait(false);
    }

    private async Task FlushAsync()
    {
        foreach (var chunk in _changes.Values.Chunk(MaxUpdatesPerEvent))
        {
            await _events.PublishAsync(new TestsUpdated(_id, chunk), _closing.Token).ConfigureAwait(false);
        }

        _changes.Clear();
        _lastFlush = _timeProvider.GetTimestamp();
    }

    private sealed record DetailsRequest(TestKey Test);

    private sealed record Imported(IReadOnlyList<TestDetails> Results);

    private sealed record Saving(string Path, SessionFile File);

    private sealed record Copying(Session Target, IReadOnlyList<TestKey> Tests, TaskCompletionSource Completion);

    private sealed record ModuleEnded(TestModule Module, string? Error);

    private sealed record RunEnded;

    private sealed class MailboxSink(ChannelWriter<object> writer) : IBackendSink
    {
        public ValueTask ReportAsync(BackendEvent backendEvent, CancellationToken cancellationToken)
        {
            return writer.WriteAsync(backendEvent, cancellationToken);
        }
    }

    private sealed class ActiveRun(RunId id, RunPlan plan, long startedAt) : IDisposable
    {
        private static readonly TestStatus[] _importance = [TestStatus.Failed, TestStatus.Aborted, TestStatus.Inconclusive, TestStatus.Passed, TestStatus.Skipped];

        private readonly CancellationTokenSource _stop = new();
        private readonly CancellationTokenSource _kill = new();
        private readonly Dictionary<ModuleKey, Dictionary<string, TestDescriptor>> _unfinished = [];
        private readonly Dictionary<TestKey, TestStatus> _finished = [];

        public RunId Id { get; } = id;

        public RunPlan Plan { get; } = plan;

        public long StartedAt { get; } = startedAt;

        public RunCancellation Cancellation => new(_stop.Token, _kill.Token);

        public Task Execution { get; set; } = Task.CompletedTask;

        public bool HasFailedModule { get; set; }

        public int Iteration { get; private set; } = 1;

        /// <summary>Prepares another repetition of a run until failure.</summary>
        /// <returns>False when the run is over. Nothing would ever fail when no test really runs, so this ends it too.</returns>
        public bool TryRepeat()
        {
            if (!Plan.UntilFailure || HasFailedModule || _stop.IsCancellationRequested || !_finished.ContainsValue(TestStatus.Passed)
                || _finished.Values.Any(status => status is not (TestStatus.Passed or TestStatus.Skipped)))
            {
                return false;
            }

            _finished.Clear();
            Iteration++;

            return true;
        }

        public string? GetModuleName(ModuleKey module)
        {
            return Plan.Modules.FirstOrDefault(work => work.Module.Key == module)?.Module.Name;
        }

        public void Track(TestDescriptor test)
        {
            if (!_unfinished.TryGetValue(test.Key.Module, out var tests))
            {
                _unfinished[test.Key.Module] = tests = new Dictionary<string, TestDescriptor>(StringComparer.Ordinal);
            }

            tests[test.Key.Uid] = test;
        }

        /// <returns>False when a more important result is already known.</returns>
        public bool TryFinish(TestDescriptor test, TestStatus status)
        {
            _unfinished.GetValueOrDefault(test.Key.Module)?.Remove(test.Key.Uid);

            if (_finished.TryGetValue(test.Key, out var known) && Array.IndexOf(_importance, known) <= Array.IndexOf(_importance, status))
            {
                return false;
            }

            _finished[test.Key] = status;

            return true;
        }

        public TestDescriptor[] TakeUnfinished(ModuleKey module)
        {
            return _unfinished.Remove(module, out var tests) ? [.. tests.Values] : [];
        }

        public async Task CancelAsync(bool force)
        {
            try
            {
                await _stop.CancelAsync().ConfigureAwait(false);

                if (force)
                {
                    await _kill.CancelAsync().ConfigureAwait(false);
                }
            }
            catch (ObjectDisposedException)
            {
                // The run ended at the same moment.
            }
        }

        public void Dispose()
        {
            _stop.Dispose();
            _kill.Dispose();
        }
    }
}

/// <summary>Everything a session needs to run tests.</summary>
/// <param name="Modules">Work of each module.</param>
/// <param name="ApplyFilters">Whether the filters in the options of a module apply.</param>
/// <param name="UntilFailure">Whether to start over until a test fails.</param>
internal sealed record RunPlan(IReadOnlyList<ModuleWork> Modules, bool ApplyFilters, bool UntilFailure);

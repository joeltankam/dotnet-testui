using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading.Channels;

using TestUI.Contracts;

namespace TestUI.Engine.Tests;

/// <summary>Runs an engine behind a JSON boundary, as if it were in another process.</summary>
internal sealed class EngineHarness : IAsyncDisposable, IArgumentParser, IProjectTools
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

    private readonly TestEngine _engine;
    private readonly List<string> _files = [];
    private readonly Dictionary<TestModule, string> _sources = [];

    public EngineHarness(params ITestBackend[] backends)
    {
        _engine = new TestEngine(this, this, backends, TimeProvider.System);
    }

    public SessionId Session { get; } = SessionId.New();

    public List<EngineEvent> Events { get; } = [];

    public List<TestModule> Modules { get; } = [];

    public TestOptions Options { get; set; } = new() { Build = false };

    public bool BuildSucceeds { get; set; } = true;

    public int BuildCount { get; private set; }

    public Dictionary<TestKey, TestStatus> Statuses => Events.OfType<TestsUpdated>()
        .SelectMany(updated => updated.Updates)
        .GroupBy(update => update.Test)
        .ToDictionary(group => group.Key, group => group.Last().Status);

    public TestModule AddModule(string name, string source = "tests.sln", string framework = "net10.0")
    {
        var path = Path.GetTempFileName();
        _files.Add(path);
        var added = new TestModule(new ModuleKey(name), name, TestPlatform.TestingPlatform, path, ProjectPath: null, framework);
        Modules.Add(added);
        _sources[added] = source;

        return added;
    }

    public async Task SendAsync(EngineCommand command)
    {
        var json = JsonSerializer.Serialize(command, ContractsJsonContext.Default.EngineCommand);
        await _engine.SendAsync(JsonSerializer.Deserialize(json, ContractsJsonContext.Default.EngineCommand)!);
    }

    public Task LaunchAsync(string source = "tests.sln")
    {
        return SendAsync(new Launch(Session, "/", [source]));
    }

    public async Task<T> WaitForAsync<T>(Func<T, bool>? predicate = null)
        where T : EngineEvent
    {
        using var timeout = new CancellationTokenSource(_timeout);

        try
        {
            while (true)
            {
                var original = await _engine.Events.ReadAsync(timeout.Token);
                var json = JsonSerializer.Serialize(original, ContractsJsonContext.Default.EngineEvent);
                var received = JsonSerializer.Deserialize(json, ContractsJsonContext.Default.EngineEvent)!;
                Events.Add(received);

                if (received is T match && (predicate is null || predicate(match)))
                {
                    return match;
                }
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"No {typeof(T).Name}. Received:\n{string.Join('\n', Events)}");
        }
        catch (ChannelClosedException)
        {
            throw new InvalidOperationException("The engine is closed.");
        }
    }

    public Task WaitForIdleAsync()
    {
        return WaitForAsync<WorkspaceChanged>(changed => changed.Activity is WorkspaceActivity.Idle);
    }

    public LaunchPlan Parse(string workingDirectory, IReadOnlyList<string> arguments)
    {
        return new LaunchPlan(arguments, Options);
    }

    public async IAsyncEnumerable<TestModule> FindModulesAsync(string source, TestOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Yield();

        foreach (var found in Modules.Where(candidate => _sources[candidate] == Path.GetFileName(source)))
        {
            yield return found;
        }
    }

    public Task<bool> BuildAsync(string source, TestOptions options, IEngineLog log, CancellationToken cancellationToken)
    {
        BuildCount++;
        return Task.FromResult(BuildSucceeds);
    }

    public async ValueTask DisposeAsync()
    {
        await _engine.DisposeAsync();
        _files.ForEach(File.Delete);
    }
}

/// <summary>A backend whose behavior is written in the test.</summary>
internal sealed class ScriptedBackend(string name, params string[] tests) : ITestBackend
{
    public string Name { get; } = name;

    public Func<BackendRunRequest, IBackendSink, RunCancellation, Task>? OnRun { get; init; }

    public Func<TestModule, Task> OnDiscover { get; init; } = _ => Task.CompletedTask;

    public string? UnsupportedReason { get; init; }

    public List<BackendRunRequest> Requests { get; } = [];

    public static TestDescriptor Describe(TestModule testModule, string test)
    {
        return new TestDescriptor(new TestKey(testModule.Key, test), test) { ClassName = "Tests", MethodName = test };
    }

    public static ValueTask ReportAsync(IBackendSink sink, TestDescriptor test, TestStatus status, string? output = null)
    {
        var details = new TestDetails(test, status) { StandardOutput = output, Duration = TimeSpan.FromMilliseconds(1) };
        return sink.ReportAsync(new TestReported(test.Key.Module, details), CancellationToken.None);
    }

    public string? GetUnsupportedReason(TestModule testModule, TestOptions options)
    {
        return UnsupportedReason;
    }

    public async Task DiscoverAsync(TestModule testModule, TestOptions options, IBackendSink sink, CancellationToken cancellationToken)
    {
        await OnDiscover(testModule);

        foreach (var test in tests)
        {
            await ReportAsync(sink, Describe(testModule, test), TestStatus.NotRun);
        }
    }

    public async Task RunAsync(BackendRunRequest request, IBackendSink sink, RunCancellation cancellation)
    {
        lock (Requests)
        {
            Requests.Add(request);
        }

        if (OnRun is not null)
        {
            await OnRun(request, sink, cancellation);
            return;
        }

        foreach (var test in request.Tests ?? [.. tests.Select(test => Describe(request.Module, test))])
        {
            await ReportAsync(sink, test, TestStatus.Running);
            await ReportAsync(sink, test, TestStatus.Passed);
        }
    }
}

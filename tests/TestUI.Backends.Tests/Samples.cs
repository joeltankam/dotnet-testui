using System.Collections.Concurrent;

using TestUI.Backends.Projects;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.Tests;

/// <summary>Builds the samples once, with the code under test, and gives access to them.</summary>
[SetUpFixture]
internal sealed class Samples
{
    public static string Directory { get; } = FindDirectory();

    public static string Solution { get; } = Path.Combine(Directory, "Samples.slnx");

    public static string VSTestProject { get; } = Path.Combine(Directory, "VSTestSample", "VSTestSample.csproj");

    [OneTimeSetUp]
    public async Task BuildAsync()
    {
        var tools = new DotnetProjectTools();
        var log = new RecordingSink();

        foreach (var source in new[] { Solution, VSTestProject })
        {
            Assert.That(await tools.BuildAsync(source, TestOptions.Default, log, CancellationToken.None), Is.True, log.ToString);
        }
    }

    public static async Task<TestModule> FindAsync(string name)
    {
        var project = Path.Combine(Directory, name, $"{name}.csproj");

        await foreach (var found in new DotnetProjectTools().FindModulesAsync(project, TestOptions.Default, CancellationToken.None))
        {
            return found;
        }

        throw new InvalidOperationException($"{name} was not recognized as a test project.");
    }

    private static string FindDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TestUI.slnx")))
            {
                return Path.Combine(directory.FullName, "samples");
            }
        }

        throw new InvalidOperationException("The repository was not found.");
    }
}

/// <summary>Keeps everything a backend reports.</summary>
internal sealed class RecordingSink : IBackendSink, IEngineLog
{
    private readonly ConcurrentQueue<BackendEvent> _events = new();

    public Action<TestDetails>? OnTest { get; init; }

    public IEnumerable<TestDetails> Tests => _events.OfType<TestReported>().Select(reported => reported.Details);

    public IEnumerable<FileProduced> Files => _events.OfType<FileProduced>();

    public IEnumerable<TestProcessStarted> Processes => _events.OfType<TestProcessStarted>();

    public Dictionary<string, TestDetails> Results => Tests
        .GroupBy(details => details.Test.DisplayName)
        .ToDictionary(group => group.Key, group => group.Last());

    public ValueTask ReportAsync(BackendEvent backendEvent, CancellationToken cancellationToken)
    {
        _events.Enqueue(backendEvent);

        if (backendEvent is TestReported reported)
        {
            OnTest?.Invoke(reported.Details);
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask WriteAsync(LogSeverity severity, string source, string message, SourceLocation? location, CancellationToken cancellationToken)
    {
        return ReportAsync(new BackendMessage(new ModuleKey(source), severity, location is null ? message : $"{message} @ {location.File}:{location.Line}"), cancellationToken);
    }

    public override string ToString()
    {
        return string.Join(Environment.NewLine, _events);
    }
}

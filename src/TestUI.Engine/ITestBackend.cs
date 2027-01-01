using TestUI.Contracts;

namespace TestUI.Engine;

/// <summary>Finds and runs tests through one official test platform.</summary>
public interface ITestBackend
{
    /// <summary>Name shown to the user.</summary>
    string Name { get; }

    /// <summary>Tells whether the backend can handle a module with the given options.</summary>
    /// <returns>Null when it can, otherwise the reason.</returns>
    string? GetUnsupportedReason(TestModule testModule, TestOptions options);

    /// <summary>Reports every test of a module, without running any.</summary>
    /// <exception cref="BackendUnavailableException">Nothing was reported, and another backend can be tried.</exception>
    /// <exception cref="TestProcessException">The test process failed.</exception>
    Task DiscoverAsync(TestModule testModule, TestOptions options, IBackendSink sink, CancellationToken cancellationToken);

    /// <summary>Runs tests and reports their progress. Returns when the test process has ended.</summary>
    /// <exception cref="BackendUnavailableException">Nothing was reported, and another backend can be tried.</exception>
    /// <exception cref="TestProcessException">The test process failed.</exception>
    /// <exception cref="OperationCanceledException">The run was stopped.</exception>
    Task RunAsync(BackendRunRequest request, IBackendSink sink, RunCancellation cancellation);
}

/// <summary>Tests that a backend must run.</summary>
/// <param name="Module">Module to run.</param>
/// <param name="Options">Options of the workspace.</param>
/// <param name="Tests">Tests to run, or null for all tests of the module.</param>
/// <param name="ApplyFilters">Whether the filters in the options apply. Always false when <paramref name="Tests"/> is given.</param>
public sealed record BackendRunRequest(
    TestModule Module,
    TestOptions Options,
    IReadOnlyList<TestDescriptor>? Tests,
    bool ApplyFilters);

/// <summary>The two ways to end a run early.</summary>
/// <param name="Stop">Ask the test process to stop.</param>
/// <param name="Kill">End the test process immediately.</param>
public readonly record struct RunCancellation(CancellationToken Stop, CancellationToken Kill);

/// <summary>Receives what a backend reports.</summary>
public interface IBackendSink
{
    /// <summary>Accepts an event. It completes later when the engine is busy, which slows the backend down.</summary>
    ValueTask ReportAsync(BackendEvent backendEvent, CancellationToken cancellationToken);
}

/// <summary>Something a backend reports about a module.</summary>
public abstract record BackendEvent(ModuleKey Module);

/// <summary>A test was found, started or finished.</summary>
public sealed record TestReported(ModuleKey Module, TestDetails Details) : BackendEvent(Module);

/// <summary>The test process started.</summary>
public sealed record TestProcessStarted(ModuleKey Module, string Backend, int ProcessId) : BackendEvent(Module);

/// <summary>The test process produced a file, for a test or for the whole module.</summary>
public sealed record FileProduced(ModuleKey Module, string Path, string Name, string? Kind, TestKey? Test = null) : BackendEvent(Module);

/// <summary>A message for the execution log.</summary>
public sealed record BackendMessage(ModuleKey Module, LogSeverity Severity, string Text) : BackendEvent(Module);

/// <summary>A backend could not start working on a module. Another one may succeed.</summary>
public sealed class BackendUnavailableException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>A test process ended in an unexpected way.</summary>
public sealed class TestProcessException(string message, Exception? innerException = null) : Exception(message, innerException);

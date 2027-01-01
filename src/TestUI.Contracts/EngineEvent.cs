using System.Text.Json.Serialization;

namespace TestUI.Contracts;

/// <summary>A notification from the engine to a user interface. Every event can be serialized.</summary>
[JsonPolymorphic]
[JsonDerivedType(typeof(WorkspaceChanged), "workspaceChanged")]
[JsonDerivedType(typeof(TestsDiscovered), "testsDiscovered")]
[JsonDerivedType(typeof(SessionClosed), "sessionClosed")]
[JsonDerivedType(typeof(SessionRestored), "sessionRestored")]
[JsonDerivedType(typeof(RunStarted), "runStarted")]
[JsonDerivedType(typeof(RunRepeated), "runRepeated")]
[JsonDerivedType(typeof(ModuleRunStarted), "moduleRunStarted")]
[JsonDerivedType(typeof(TestsUpdated), "testsUpdated")]
[JsonDerivedType(typeof(ArtifactProduced), "artifactProduced")]
[JsonDerivedType(typeof(RunFinished), "runFinished")]
[JsonDerivedType(typeof(TestDetailsLoaded), "testDetailsLoaded")]
[JsonDerivedType(typeof(LogWritten), "logWritten")]
public abstract record EngineEvent;

/// <summary>The opened sources, the modules or the current activity changed.</summary>
public sealed record WorkspaceChanged(
    IReadOnlyList<string> Sources,
    IReadOnlyList<ModuleSnapshot> Modules,
    WorkspaceActivity Activity) : EngineEvent;

/// <summary>State of one module in the workspace.</summary>
/// <param name="Module">The module.</param>
/// <param name="State">Whether its tests are known.</param>
/// <param name="Message">Reason of a failure.</param>
/// <param name="IsOutOfDate">Whether a source file of its project is newer than its assembly.</param>
public sealed record ModuleSnapshot(TestModule Module, ModuleState State, string? Message, bool IsOutOfDate = false);

/// <summary>Whether the tests of a module are known.</summary>
public enum ModuleState
{
    /// <summary>The assembly does not exist yet.</summary>
    NotBuilt,

    /// <summary>The tests are being found.</summary>
    Discovering,

    /// <summary>The tests are known.</summary>
    Ready,

    /// <summary>The tests could not be found.</summary>
    Failed,
}

/// <summary>What the workspace is doing.</summary>
public enum WorkspaceActivity
{
    /// <summary>Nothing.</summary>
    Idle,

    /// <summary>Reading solutions and projects.</summary>
    Loading,

    /// <summary>Building.</summary>
    Building,

    /// <summary>Finding tests.</summary>
    Discovering,
}

/// <summary>The complete list of tests of a module, which replaces any previous list.</summary>
public sealed record TestsDiscovered(ModuleKey Module, IReadOnlyList<TestDescriptor> Tests) : EngineEvent;

/// <summary>An event about one session.</summary>
/// <param name="Session">The session.</param>
public abstract record SessionEvent(SessionId Session) : EngineEvent;

/// <summary>A session was closed.</summary>
public sealed record SessionClosed(SessionId Session) : SessionEvent(Session);

/// <summary>A session file gave its name and options to a session. Its results follow.</summary>
/// <param name="Session">The session.</param>
/// <param name="Name">Name of the saved session.</param>
/// <param name="Options">Options of the saved session.</param>
public sealed record SessionRestored(SessionId Session, string Name, SessionOptions Options) : SessionEvent(Session);

/// <summary>A run started.</summary>
public sealed record RunStarted(SessionId Session, RunId Run) : SessionEvent(Session);

/// <summary>Every test passed, and a run until failure starts over.</summary>
/// <param name="Session">Session of the run.</param>
/// <param name="Run">The run.</param>
/// <param name="Iteration">Number of the repetition that starts. The first one, which has no event, is 1.</param>
public sealed record RunRepeated(SessionId Session, RunId Run, int Iteration) : SessionEvent(Session);

/// <summary>A module started running.</summary>
/// <param name="Session">Session of the run.</param>
/// <param name="Module">The module.</param>
/// <param name="Backend">Name of the backend that runs it.</param>
/// <param name="ProcessId">Process started by the backend.</param>
public sealed record ModuleRunStarted(SessionId Session, ModuleKey Module, string Backend, int ProcessId) : SessionEvent(Session);

/// <summary>A batch of status changes, with at most one change per test.</summary>
public sealed record TestsUpdated(SessionId Session, IReadOnlyList<TestUpdate> Updates) : SessionEvent(Session);

/// <summary>New status of a test.</summary>
/// <param name="Test">The test.</param>
/// <param name="Status">Its status.</param>
/// <param name="Duration">Execution time, once finished.</param>
/// <param name="Descriptor">Description of the test, sent the first time it is reported in the session.</param>
public sealed record TestUpdate(TestKey Test, TestStatus Status, TimeSpan? Duration, TestDescriptor? Descriptor);

/// <summary>A run produced a file, such as a report or a screenshot.</summary>
/// <param name="Session">Session of the run.</param>
/// <param name="Module">Module that produced the file.</param>
/// <param name="Path">Full path of the file.</param>
/// <param name="Name">Name to display.</param>
/// <param name="Kind">Format of the file as declared by its producer, when known.</param>
/// <param name="Test">Test that attached the file, or null for a file of the whole module.</param>
public sealed record ArtifactProduced(SessionId Session, ModuleKey Module, string Path, string Name, string? Kind, TestKey? Test = null) : SessionEvent(Session);

/// <summary>A run ended.</summary>
public sealed record RunFinished(SessionId Session, RunId Run, RunOutcome Outcome, TimeSpan Duration) : SessionEvent(Session);

/// <summary>How a run ended. It does not tell whether tests passed.</summary>
public enum RunOutcome
{
    /// <summary>Every module ran to its end.</summary>
    Completed,

    /// <summary>The user stopped it.</summary>
    Stopped,

    /// <summary>At least one module could not run to its end.</summary>
    Failed,
}

/// <summary>Answer to <see cref="LoadTestDetails"/>.</summary>
/// <param name="Session">Session of the result.</param>
/// <param name="Details">The result.</param>
/// <param name="StackTrace">Lines of the stack trace, with the source files that exist on this computer.</param>
/// <param name="Source">Code that failed, or code of the test.</param>
public sealed record TestDetailsLoaded(
    SessionId Session,
    TestDetails Details,
    IReadOnlyList<StackTraceLine> StackTrace,
    SourceSnippet? Source) : SessionEvent(Session);

/// <summary>An entry was added to the execution log.</summary>
/// <param name="Time">When it was written.</param>
/// <param name="Severity">Its importance.</param>
/// <param name="Source">The file or module it is about.</param>
/// <param name="Message">The text.</param>
/// <param name="Location">The position in a source file it points to, such as the line of a build error.</param>
public sealed record LogWritten(DateTimeOffset Time, LogSeverity Severity, string Source, string Message, SourceLocation? Location = null) : EngineEvent;

/// <summary>Importance of a log entry.</summary>
public enum LogSeverity
{
    /// <summary>Useful to understand what happened.</summary>
    Information,

    /// <summary>Unexpected, but the operation continues.</summary>
    Warning,

    /// <summary>The operation failed.</summary>
    Error,
}

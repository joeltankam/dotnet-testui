using System.Text.Json.Serialization;

namespace TestUI.Contracts;

/// <summary>A request from a user interface to the engine. Every command can be serialized.</summary>
[JsonPolymorphic]
[JsonDerivedType(typeof(Launch), "launch")]
[JsonDerivedType(typeof(OpenSources), "openSources")]
[JsonDerivedType(typeof(CloseSources), "closeSources")]
[JsonDerivedType(typeof(RefreshTests), "refreshTests")]
[JsonDerivedType(typeof(BuildSources), "buildSources")]
[JsonDerivedType(typeof(CancelWorkspaceActivity), "cancelWorkspaceActivity")]
[JsonDerivedType(typeof(StartRun), "startRun")]
[JsonDerivedType(typeof(RepeatRun), "repeatRun")]
[JsonDerivedType(typeof(StopRun), "stopRun")]
[JsonDerivedType(typeof(CloseSession), "closeSession")]
[JsonDerivedType(typeof(LoadTestDetails), "loadTestDetails")]
[JsonDerivedType(typeof(ImportResults), "importResults")]
[JsonDerivedType(typeof(SetSessionOptions), "setSessionOptions")]
[JsonDerivedType(typeof(SaveSession), "saveSession")]
[JsonDerivedType(typeof(DuplicateSession), "duplicateSession")]
public abstract record EngineCommand;

/// <summary>Opens and runs tests as <c>dotnet test</c> would with the same arguments.</summary>
/// <param name="Session">Session that receives the results.</param>
/// <param name="WorkingDirectory">Directory that relative paths refer to.</param>
/// <param name="Arguments">Arguments of <c>dotnet test</c>.</param>
public sealed record Launch(SessionId Session, string WorkingDirectory, IReadOnlyList<string> Arguments) : EngineCommand;

/// <summary>Adds solutions, projects or assemblies and shows the tests of their last build.</summary>
public sealed record OpenSources(IReadOnlyList<string> Paths) : EngineCommand;

/// <summary>Closes every source and forgets its tests.</summary>
public sealed record CloseSources : EngineCommand;

/// <summary>Finds the tests again in every module.</summary>
public sealed record RefreshTests : EngineCommand;

/// <summary>Builds the opened solutions and projects, then finds their tests.</summary>
public sealed record BuildSources : EngineCommand;

/// <summary>Cancels loading, building or finding tests.</summary>
public sealed record CancelWorkspaceActivity : EngineCommand;

/// <summary>Runs tests in a session, which is created if needed.</summary>
/// <param name="Session">Session that receives the results.</param>
/// <param name="Selection">Tests to run.</param>
/// <param name="UntilFailure">Whether to run the tests again and again until one fails or the run is stopped.</param>
public sealed record StartRun(SessionId Session, TestSelection Selection, bool UntilFailure = false) : EngineCommand;

/// <summary>Runs the tests of the last run of a session again.</summary>
public sealed record RepeatRun(SessionId Session) : EngineCommand;

/// <summary>Stops the current run of a session.</summary>
/// <param name="Session">Session to stop.</param>
/// <param name="Force">Whether to kill the test processes instead of asking them to stop.</param>
public sealed record StopRun(SessionId Session, bool Force) : EngineCommand;

/// <summary>Stops and forgets a session.</summary>
public sealed record CloseSession(SessionId Session) : EngineCommand;

/// <summary>Requests the result of one test, answered by <see cref="TestDetailsLoaded"/>.</summary>
public sealed record LoadTestDetails(SessionId Session, TestKey Test) : EngineCommand;

/// <summary>
/// Shows the results of a file in a session. A session file (<c>.testuisession</c>) also opens its sources and restores
/// the session; the results of a test results file (<c>.trx</c>) cannot run.
/// </summary>
/// <param name="Session">Session that receives the results.</param>
/// <param name="Path">Full path of the file.</param>
public sealed record ImportResults(SessionId Session, string Path) : EngineCommand;

/// <summary>Changes how a session builds and runs its tests, from its next run on.</summary>
/// <param name="Session">The session.</param>
/// <param name="Options">The new options.</param>
public sealed record SetSessionOptions(SessionId Session, SessionOptions Options) : EngineCommand;

/// <summary>Writes the results, the options and the sources of a session to a session file.</summary>
/// <param name="Session">The session.</param>
/// <param name="Path">Full path of the file.</param>
/// <param name="Name">Name of the session.</param>
/// <param name="Options">Options of the session.</param>
public sealed record SaveSession(SessionId Session, string Path, string Name, SessionOptions Options) : EngineCommand;

/// <summary>Copies the retained results and run options of a session into a new session.</summary>
/// <param name="Source">The original session.</param>
/// <param name="Target">The new session.</param>
/// <param name="Tests">Tests whose results the user has retained in the original session.</param>
public sealed record DuplicateSession(SessionId Source, SessionId Target, IReadOnlyList<TestKey> Tests) : EngineCommand;

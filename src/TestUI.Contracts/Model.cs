using System.Text.Json.Serialization;

namespace TestUI.Contracts;

/// <summary>Identifies a test module: one assembly built for one target framework.</summary>
public readonly record struct ModuleKey(string Value)
{
    /// <inheritdoc />
    public override string ToString()
    {
        return Value;
    }
}

/// <summary>Identifies a test by its module and the id given by its test framework. Display names are never identities.</summary>
public readonly record struct TestKey(ModuleKey Module, string Uid);

/// <summary>Identifies a session: a set of results shown on the test tree.</summary>
public readonly record struct SessionId(Guid Value)
{
    /// <summary>Creates a new unique identifier.</summary>
    public static SessionId New()
    {
        return new SessionId(Guid.NewGuid());
    }
}

/// <summary>Identifies one execution of tests in a session.</summary>
public readonly record struct RunId(Guid Value)
{
    /// <summary>Creates a new unique identifier.</summary>
    public static RunId New()
    {
        return new RunId(Guid.NewGuid());
    }
}

/// <summary>The official platform that runs the tests of a module.</summary>
public enum TestPlatform
{
    /// <summary>Microsoft.Testing.Platform.</summary>
    TestingPlatform,

    /// <summary>VSTest.</summary>
    VSTest,
}

/// <summary>An assembly that contains tests.</summary>
/// <param name="Key">Identity of the module.</param>
/// <param name="Name">Short name to display.</param>
/// <param name="Platform">Platform that runs its tests.</param>
/// <param name="AssemblyPath">Full path of the built assembly, which may not exist yet.</param>
/// <param name="ProjectPath">Full path of the project, or null when the assembly was opened directly.</param>
/// <param name="TargetFramework">Target framework moniker, when known.</param>
public sealed record TestModule(
    ModuleKey Key,
    string Name,
    TestPlatform Platform,
    string AssemblyPath,
    string? ProjectPath,
    string? TargetFramework);

/// <summary>A position in a source file.</summary>
/// <param name="File">Full path of the file.</param>
/// <param name="Line">1-based line number.</param>
public sealed record SourceLocation(string File, int Line);

/// <summary>A line of a stack trace.</summary>
/// <param name="Text">The line, without indentation.</param>
/// <param name="Location">Where it points to, when that file exists.</param>
public sealed record StackTraceLine(string Text, SourceLocation? Location);

/// <summary>A few lines of a source file.</summary>
/// <param name="Location">The line of interest.</param>
/// <param name="FirstLine">1-based number of the first line.</param>
/// <param name="Lines">The lines.</param>
public sealed record SourceSnippet(SourceLocation Location, int FirstLine, IReadOnlyList<string> Lines);

/// <summary>What is known about a test without running it.</summary>
public sealed record TestDescriptor(TestKey Key, string DisplayName)
{
    /// <summary>Namespace of the test class, or an empty string.</summary>
    public string Namespace { get; init; } = string.Empty;

    /// <summary>Name of the test class without its namespace, or an empty string.</summary>
    public string ClassName { get; init; } = string.Empty;

    /// <summary>Name of the test method without parameters, or an empty string.</summary>
    public string MethodName { get; init; } = string.Empty;

    /// <summary>Normalized categories.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>Where the test is defined, when known.</summary>
    public SourceLocation? Location { get; init; }
}

/// <summary>State of a test in a session.</summary>
public enum TestStatus
{
    /// <summary>Never executed in the session.</summary>
    NotRun,

    /// <summary>Waiting for its turn in the current run.</summary>
    Pending,

    /// <summary>Executing now.</summary>
    Running,

    /// <summary>Succeeded.</summary>
    Passed,

    /// <summary>Failed, timed out or ended with an error.</summary>
    Failed,

    /// <summary>Skipped by the test framework.</summary>
    Skipped,

    /// <summary>Interrupted before it finished.</summary>
    Aborted,

    /// <summary>Expected to run, but no result was reported.</summary>
    Inconclusive,
}

/// <summary>A set of tests: complete modules, individual tests, or both. When both are empty, every test.</summary>
public sealed record TestSelection(IReadOnlyList<ModuleKey> Modules, IReadOnlyList<TestKey> Tests)
{
    /// <summary>Every test of every module.</summary>
    public static TestSelection All { get; } = new([], []);

    /// <summary>Whether the selection means every test.</summary>
    [JsonIgnore]
    public bool IsAll => Modules.Count == 0 && Tests.Count == 0;
}

/// <summary>Result of a test, loaded on demand because it can be large.</summary>
public sealed record TestDetails(TestDescriptor Test, TestStatus Status)
{
    /// <summary>Execution time, when known.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>Failure message or skip reason.</summary>
    public string? Message { get; init; }

    /// <summary>Stack trace of the failure.</summary>
    public string? StackTrace { get; init; }

    /// <summary>Expected value, when the framework reports it separately.</summary>
    public string? Expected { get; init; }

    /// <summary>Actual value, when the framework reports it separately.</summary>
    public string? Actual { get; init; }

    /// <summary>Standard output of the test.</summary>
    public string? StandardOutput { get; init; }

    /// <summary>Standard error of the test.</summary>
    public string? StandardError { get; init; }
}

/// <summary>How a session builds and runs its tests. Null values keep those of the sources.</summary>
public sealed record SessionOptions
{
    /// <summary>The options of the sources.</summary>
    public static SessionOptions Default { get; } = new();

    /// <summary>Build configuration, such as <c>Release</c>.</summary>
    public string? Configuration { get; init; }

    /// <summary>Target framework whose tests run. The others are left out.</summary>
    public string? TargetFramework { get; init; }

    /// <summary>Whether to build the projects of the tests before each run.</summary>
    public bool BuildBeforeRun { get; init; }
}

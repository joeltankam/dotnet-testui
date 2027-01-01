using TestUI.Contracts;

namespace TestUI.Engine;

/// <summary>What the arguments of <c>dotnet test</c> mean for the engine and its backends.</summary>
public sealed record TestOptions
{
    /// <summary>No arguments.</summary>
    public static TestOptions Default { get; } = new();

    /// <summary>Directory of the command line, where test processes start. Null when there was no command line.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>Arguments for <c>dotnet build</c>, such as the configuration.</summary>
    public IReadOnlyList<string> BuildArguments { get; init; } = [];

    /// <summary>MSBuild properties with the same meaning as <see cref="BuildArguments"/>, for reading projects.</summary>
    public IReadOnlyDictionary<string, string> ProjectProperties { get; init; } = new Dictionary<string, string>();

    /// <summary>Target framework to keep, or null for all.</summary>
    public string? TargetFramework { get; init; }

    /// <summary>Whether to build before the first run.</summary>
    public bool Build { get; init; } = true;

    /// <summary>Whether to find the tests without running them.</summary>
    public bool DiscoverOnly { get; init; }

    /// <summary>Arguments for the test application, without filters.</summary>
    public IReadOnlyList<string> ApplicationArguments { get; init; } = [];

    /// <summary>Arguments for the test application that choose tests.</summary>
    public IReadOnlyList<string> FilterArguments { get; init; } = [];

    /// <summary>Tree filter expression of Microsoft.Testing.Platform.</summary>
    public string? TreeFilter { get; init; }

    /// <summary>Arguments that only <c>dotnet test</c> itself understands.</summary>
    public IReadOnlyList<string> SdkArguments { get; init; } = [];

    /// <summary>Every argument except the sources, unchanged, for backends that start <c>dotnet test</c>.</summary>
    public IReadOnlyList<string> OriginalArguments { get; init; } = [];

    /// <summary>Environment variables of the test processes.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>Number of modules to run at the same time, or null for the default.</summary>
    public int? MaxParallelModules { get; init; }

    /// <summary>Whether some tests are left out by a filter.</summary>
    public bool HasFilter => FilterArguments.Count > 0 || TreeFilter is not null;
}

/// <summary>Meaning of a command line.</summary>
/// <param name="Sources">Full paths of the solutions, projects or assemblies to open.</param>
/// <param name="Options">Everything else.</param>
public sealed record LaunchPlan(IReadOnlyList<string> Sources, TestOptions Options);

/// <summary>Understands the arguments of <c>dotnet test</c>.</summary>
public interface IArgumentParser
{
    /// <summary>Parses arguments relative to a working directory.</summary>
    /// <exception cref="ArgumentException">The arguments are invalid. The message can be shown to the user.</exception>
    LaunchPlan Parse(string workingDirectory, IReadOnlyList<string> arguments);
}

/// <summary>Reads and builds solutions and projects.</summary>
public interface IProjectTools
{
    /// <summary>Finds the test modules of a solution, a project or an assembly.</summary>
    /// <exception cref="ProjectToolsException">The source cannot be read. The message can be shown to the user.</exception>
    IAsyncEnumerable<TestModule> FindModulesAsync(string source, TestOptions options, CancellationToken cancellationToken);

    /// <summary>Builds a solution or a project. Does nothing for an assembly.</summary>
    /// <returns>Whether the build succeeded.</returns>
    Task<bool> BuildAsync(string source, TestOptions options, IEngineLog log, CancellationToken cancellationToken);
}

/// <summary>A source could not be read.</summary>
public sealed class ProjectToolsException(string message, Exception? innerException = null) : Exception(message, innerException);

/// <summary>Writes to the execution log.</summary>
public interface IEngineLog
{
    /// <summary>Adds an entry.</summary>
    ValueTask WriteAsync(LogSeverity severity, string source, string message, CancellationToken cancellationToken)
    {
        return WriteAsync(severity, source, message, location: null, cancellationToken);
    }

    /// <summary>Adds an entry about a position in a source file, such as a build error.</summary>
    ValueTask WriteAsync(LogSeverity severity, string source, string message, SourceLocation? location, CancellationToken cancellationToken);
}

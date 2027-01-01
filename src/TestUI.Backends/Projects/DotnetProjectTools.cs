using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

using Microsoft.VisualStudio.SolutionPersistence.Model;
using Microsoft.VisualStudio.SolutionPersistence.Serializer;

using TestUI.Backends.Processes;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.Projects;

/// <summary>Reads and builds projects with the .NET CLI.</summary>
public sealed class DotnetProjectTools : IProjectTools
{
    private static readonly string[] _projectExtensions = [".csproj", ".fsproj", ".vbproj"];
    private static readonly string _dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } path ? path : "dotnet";

    /// <inheritdoc />
    public async IAsyncEnumerable<TestModule> FindModulesAsync(
        string source,
        TestOptions options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (IsAssembly(source))
        {
            yield return AssemblyInspector.Read(source);
            yield break;
        }

        var projects = await GetProjectsAsync(source, cancellationToken).ConfigureAwait(false);
        using var limit = new SemaphoreSlim(Math.Max(1, Environment.ProcessorCount / 2));
        var readings = projects.Select(project => ReadProjectAsync(project, options, limit, cancellationToken)).ToList();

        var errors = new List<string>();

        await foreach (var reading in Task.WhenEach(readings).ConfigureAwait(false))
        {
            var (modules, error) = await reading.ConfigureAwait(false);

            foreach (var found in modules)
            {
                yield return found;
            }

            if (error is not null)
            {
                errors.Add(error);
            }
        }

        // At the end, so that one broken project does not hide the others.
        if (errors.Count > 0)
        {
            throw new ProjectToolsException(string.Join(Environment.NewLine, errors));
        }
    }

    /// <inheritdoc />
    public async Task<bool> BuildAsync(string source, TestOptions options, IEngineLog log, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(log);

        if (IsAssembly(source))
        {
            return true;
        }

        var name = Path.GetFileName(source);
        string[] arguments = ["build", source, "--nologo", "-consoleLoggerParameters:NoSummary", .. options.BuildArguments];
        await log.WriteAsync(LogSeverity.Information, name, $"dotnet {string.Join(' ', arguments)}", cancellationToken).ConfigureAwait(false);

        var lines = Channel.CreateUnbounded<string>();
        var process = Start(arguments, source, line => lines.Writer.TryWrite(line));
        await using var ownedProcess = process.ConfigureAwait(false);
        var exit = WaitAsync();
        var reported = new HashSet<string>(StringComparer.Ordinal);

        // MSBuild repeats a diagnostic for every target framework.
        await foreach (var line in lines.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            var text = line.Trim();

            if (GetSeverity(text) is { } severity && reported.Add(text))
            {
                await log.WriteAsync(severity, name, text, MSBuildDiagnostic.GetLocation(text), cancellationToken).ConfigureAwait(false);
            }
        }

        await exit.ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            await log.WriteAsync(LogSeverity.Error, name, reported.Count > 0 ? "The build failed." : process.LastOutput, cancellationToken).ConfigureAwait(false);
        }

        return process.ExitCode == 0;

        async Task WaitAsync()
        {
            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                lines.Writer.Complete();
            }
        }
    }

    private static bool IsAssembly(string source)
    {
        return Path.GetExtension(source).ToUpperInvariant() is ".DLL" or ".EXE";
    }

    private static LogSeverity? GetSeverity(string line)
    {
        if (line.Contains(": error ", StringComparison.Ordinal))
        {
            return LogSeverity.Error;
        }

        return line.Contains(": warning ", StringComparison.Ordinal) ? LogSeverity.Warning : null;
    }

    private static ChildProcess Start(IEnumerable<string> arguments, string source, Action<string>? onLine)
    {
        try
        {
            return ChildProcess.Start(_dotnet, arguments, Path.GetDirectoryName(source)!, onLine: onLine);
        }
        catch (Win32Exception exception)
        {
            throw new ProjectToolsException($"The dotnet command could not be started: {exception.Message}", exception);
        }
    }

    private static async Task<IReadOnlyList<string>> GetProjectsAsync(string source, CancellationToken cancellationToken)
    {
        if (!File.Exists(source))
        {
            throw new ProjectToolsException($"{source} does not exist.");
        }

        if (_projectExtensions.Contains(Path.GetExtension(source), StringComparer.OrdinalIgnoreCase))
        {
            return [source];
        }

        var (solutionPath, selected) = Path.GetExtension(source).Equals(".slnf", StringComparison.OrdinalIgnoreCase)
            ? await ReadSolutionFilterAsync(source, cancellationToken).ConfigureAwait(false)
            : (source, null);
        var serializer = SolutionSerializers.GetSerializerByMoniker(solutionPath)
            ?? throw new ProjectToolsException($"{Path.GetExtension(source)} files are not supported.");

        try
        {
            var solution = await serializer.OpenAsync(solutionPath, cancellationToken).ConfigureAwait(false);
            var directory = Path.GetDirectoryName(solutionPath)!;

            return
            [
                .. solution.SolutionProjects
                    .Select(project => ResolvePath(project.FilePath, directory))
                    .Where(project => selected is null || selected.Contains(project))
                    .Where(project => _projectExtensions.Contains(Path.GetExtension(project), StringComparer.OrdinalIgnoreCase)),
            ];
        }
        catch (SolutionException exception)
        {
            throw new ProjectToolsException(exception.Message, exception);
        }
    }

    private static async Task<(string Solution, HashSet<string> Projects)> ReadSolutionFilterAsync(string source, CancellationToken cancellationToken)
    {
        try
        {
            using var file = File.OpenRead(source);
            using var document = await JsonDocument.ParseAsync(file, cancellationToken: cancellationToken).ConfigureAwait(false);
            var filter = document.RootElement.GetProperty("solution");
            var solution = ResolvePath(ReadPath(filter.GetProperty("path")), Path.GetDirectoryName(source)!);
            var directory = Path.GetDirectoryName(solution)!;
            var projects = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

            foreach (var project in filter.GetProperty("projects").EnumerateArray())
            {
                projects.Add(ResolvePath(ReadPath(project), directory));
            }

            return (solution, projects);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            throw new ProjectToolsException($"Could not read solution filter '{source}': {exception.Message}", exception);
        }

        static string ReadPath(JsonElement element)
        {
            return element.GetString() is { Length: > 0 } path ? path : throw new InvalidOperationException("Expected a nonempty path.");
        }
    }

    private static string ResolvePath(string path, string directory)
    {
        return Path.GetFullPath(path.Replace('\\', Path.DirectorySeparatorChar), directory);
    }

    private static async Task<(IReadOnlyList<TestModule> Modules, string? Error)> ReadProjectAsync(string project, TestOptions options, SemaphoreSlim limit, CancellationToken cancellationToken)
    {
        await limit.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var properties = await EvaluateAsync(project, options, options.TargetFramework, cancellationToken).ConfigureAwait(false);

            if (properties.TargetPath.Length > 0 || properties.TargetFrameworks.Length == 0)
            {
                return (ToModules(project, properties), null);
            }

            var modules = new List<TestModule>();

            foreach (var framework in properties.TargetFrameworks.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                modules.AddRange(ToModules(project, await EvaluateAsync(project, options, framework, cancellationToken).ConfigureAwait(false)));
            }

            return (modules, null);
        }
        catch (ProjectToolsException exception)
        {
            return ([], exception.Message);
        }
        finally
        {
            limit.Release();
        }
    }

    private static TestModule[] ToModules(string project, ProjectProperties properties)
    {
        var isTestingPlatform = IsTrue(properties.IsTestingPlatformApplication);

        if (!isTestingPlatform && !IsTrue(properties.IsTestProject))
        {
            return [];
        }

        var key = new ModuleKey($"{properties.TargetPath}|{properties.TargetFramework}");

        return
        [
            new TestModule(
                key,
                Path.GetFileNameWithoutExtension(properties.TargetPath),
                isTestingPlatform ? TestPlatform.TestingPlatform : TestPlatform.VSTest,
                properties.TargetPath,
                project,
                properties.TargetFramework),
        ];
    }

    private static bool IsTrue(string value)
    {
        return value.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<ProjectProperties> EvaluateAsync(string project, TestOptions options, string? framework, CancellationToken cancellationToken)
    {
        List<string> arguments =
        [
            "msbuild",
            project,
            "-nologo",
            $"-getProperty:{string.Join(',', ProjectProperties.Names)}",
            .. options.ProjectProperties.Select(property => $"-p:{property.Key}={property.Value}"),
        ];

        if (framework is not null)
        {
            arguments.Add($"-p:TargetFramework={framework}");
        }

        var output = new StringBuilder();
        var process = Start(arguments, project, line =>
        {
            lock (output)
            {
                output.AppendLine(line);
            }
        });
        await using var ownedProcess = process.ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            throw new ProjectToolsException($"{project} could not be read.{Environment.NewLine}{process.LastOutput}");
        }

        try
        {
            using var document = JsonDocument.Parse(output.ToString());
            return ProjectProperties.Read(document.RootElement.GetProperty("Properties"));
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException)
        {
            throw new ProjectToolsException($"{project} could not be read. Unexpected output: {process.LastOutput}", exception);
        }
    }

    private sealed record ProjectProperties(
        string TargetPath,
        string TargetFramework,
        string TargetFrameworks,
        string IsTestProject,
        string IsTestingPlatformApplication)
    {
        public static string[] Names { get; } =
            [nameof(TargetPath), nameof(TargetFramework), nameof(TargetFrameworks), nameof(IsTestProject), nameof(IsTestingPlatformApplication)];

        public static ProjectProperties Read(JsonElement properties)
        {
            return new ProjectProperties(
                Get(nameof(TargetPath)),
                Get(nameof(TargetFramework)),
                Get(nameof(TargetFrameworks)),
                Get(nameof(IsTestProject)),
                Get(nameof(IsTestingPlatformApplication)));

            string Get(string name)
            {
                return properties.GetProperty(name).GetString() ?? string.Empty;
            }
        }
    }
}

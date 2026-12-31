using System.ComponentModel;

using TestUI.Backends.Processes;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends;

/// <summary>Builds and runs a <c>dotnet test</c> command for one module.</summary>
internal static class DotnetTest
{
    // Windows accepts about 32,000 characters. The rest is for the other arguments.
    private const int MaxFilterLength = 24_000;

    /// <summary>Folder of the files that <c>dotnet test</c> loads or starts for TestUI.</summary>
    public static string ExtensionDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "extensions");

    /// <summary>
    /// Gets the arguments of the user without those that TestUI decides: the build, the list of tests, and the filters
    /// unless they apply.
    /// </summary>
    /// <returns>The arguments before and after <c>--</c>, which separates those of the test application.</returns>
    public static (List<string> Options, List<string> ApplicationArguments) GetUserArguments(TestOptions options, bool keepFilters)
    {
        var arguments = options.OriginalArguments.ToList();
        var separator = arguments.IndexOf("--");
        var application = separator < 0 ? [] : arguments[(separator + 1)..];
        var before = separator < 0 ? arguments : arguments[..separator];

        return (Clean(before, keepFilters), Clean(application, keepFilters));
    }

    /// <exception cref="TestProcessException">The filter is too long for a command line.</exception>
    public static string CheckFilter(string filter, string separatedFilter)
    {
        return filter.Length <= MaxFilterLength
            ? separatedFilter
            : throw new TestProcessException("Too many tests are selected for one command line. Select a whole project, or fewer tests.");
    }

    /// <summary>Starts the command in the directory of the user, or of the module.</summary>
    /// <exception cref="BackendUnavailableException">The dotnet command cannot be started.</exception>
    public static ChildProcess Start(TestModule testModule, TestOptions options, IEnumerable<string> arguments, Dictionary<string, string> environment)
    {
        var directory = options.WorkingDirectory ?? Path.GetDirectoryName(testModule.ProjectPath ?? testModule.AssemblyPath)!;

        foreach (var (name, value) in options.Environment)
        {
            environment[name] = value;
        }

        try
        {
            return ChildProcess.Start("dotnet", ["test", .. arguments], directory, environment);
        }
        catch (Win32Exception exception)
        {
            throw new BackendUnavailableException($"The dotnet command could not be started: {exception.Message}", exception);
        }
    }

    private static List<string> Clean(List<string> arguments, bool keepFilters)
    {
        var kept = new List<string>();

        for (var index = 0; index < arguments.Count; index++)
        {
            var name = arguments[index].Split('=', ':')[0];
            var isFilter = name is "--filter" or "--treenode-filter" || name.StartsWith("--filter-", StringComparison.Ordinal);

            if (name is not ("--no-build" or "--list-tests" or "-t") && (keepFilters || !isFilter))
            {
                kept.Add(arguments[index]);
                continue;
            }

            // Skip the values too, if they are separate arguments.
            while (name != "--no-build" && name == arguments[index] && index + 1 < arguments.Count && !arguments[index + 1].StartsWith('-'))
            {
                index++;
                name = arguments[index];
            }
        }

        return kept;
    }
}

using System.IO.Enumeration;

using TestUI.Contracts;

namespace TestUI.Engine.Workspaces;

/// <summary>Tells whether the sources of a project changed after its assembly was built.</summary>
internal static class BuildFreshness
{
    private static readonly HashSet<string> _sourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".fs", ".vb", ".csproj", ".fsproj", ".vbproj", ".props", ".targets", ".resx",
    };

    private static readonly HashSet<string> _outputDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "artifacts", "node_modules", "TestResults",
    };

    /// <summary>Stops at the first newer file, and returns false when it cannot tell.</summary>
    public static bool IsOutOfDate(TestModule testModule)
    {
        if (testModule.ProjectPath is not { } project || Path.GetDirectoryName(project) is not { } directory)
        {
            return false;
        }

        try
        {
            var assembly = new FileInfo(testModule.AssemblyPath);

            if (!assembly.Exists)
            {
                return false;
            }

            var built = assembly.LastWriteTimeUtc;
            var newer = new FileSystemEnumerable<bool>(directory, (ref entry) => true, new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            {
                ShouldRecursePredicate = (ref entry) => !entry.IsHidden && !_outputDirectories.Contains(entry.FileName.ToString()),
                ShouldIncludePredicate = (ref entry) => !entry.IsDirectory
                    && entry.LastWriteTimeUtc > built
                    && _sourceExtensions.Contains(Path.GetExtension(entry.FileName).ToString()),
            };

            return newer.Any();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

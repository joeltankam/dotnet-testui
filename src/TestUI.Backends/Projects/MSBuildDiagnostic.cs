using System.Globalization;
using System.Text.RegularExpressions;

using TestUI.Contracts;

namespace TestUI.Backends.Projects;

/// <summary>Reads the canonical format of MSBuild diagnostics: <c>File.cs(12,5): error CS1002: ; expected [Project.csproj]</c>.</summary>
internal static partial class MSBuildDiagnostic
{
    /// <summary>The file and line of a diagnostic, when it names an absolute path.</summary>
    public static SourceLocation? GetLocation(string line)
    {
        var match = Canonical().Match(line);

        if (!match.Success || !Path.IsPathFullyQualified(match.Groups["file"].Value))
        {
            return null;
        }

        return new SourceLocation(match.Groups["file"].Value, int.Parse(match.Groups["line"].Value, CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"^(?<file>[^(]+)\((?<line>\d+)(?:,\d+){0,3}\)\s*:\s*(?:error|warning)\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Canonical();
}

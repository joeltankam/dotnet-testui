using System.Globalization;
using System.Text.RegularExpressions;

using TestUI.Contracts;

namespace TestUI.Engine.Sessions;

/// <summary>Finds the source code of a result.</summary>
internal static partial class SourceReader
{
    private const int LinesBefore = 6;
    private const int LinesAfter = 3;

    /// <summary>Splits a stack trace and finds the files that exist on this computer.</summary>
    public static IReadOnlyList<StackTraceLine> ReadStackTrace(string? stackTrace)
    {
        if (string.IsNullOrWhiteSpace(stackTrace))
        {
            return [];
        }

        var exists = new Dictionary<string, bool>(StringComparer.Ordinal);

        return [.. stackTrace.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(line => new StackTraceLine(line, FindLocation(line)))];

        SourceLocation? FindLocation(string line)
        {
            var match = Location.Match(line);

            if (!match.Success || !int.TryParse(match.Groups["line"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return null;
            }

            var file = match.Groups["file"].Value;

            if (!exists.TryGetValue(file, out var isFound))
            {
                exists[file] = isFound = File.Exists(file);
            }

            return isFound ? new SourceLocation(file, number) : null;
        }
    }

    /// <summary>Reads the lines around the failure: the last frame of the test itself or, without one, the first frame with a file.</summary>
    public static async Task<SourceSnippet?> ReadSnippetAsync(TestDescriptor test, IReadOnlyList<StackTraceLine> stackTrace, CancellationToken cancellationToken)
    {
        var located = stackTrace.Where(line => line.Location is not null).ToList();
        var ownFrame = test.MethodName.Length == 0 ? null : located.LastOrDefault(line => line.Text.Contains($".{test.MethodName}", StringComparison.Ordinal));
        var location = (ownFrame ?? located.FirstOrDefault())?.Location ?? test.Location;

        if (location is null || !File.Exists(location.File))
        {
            return null;
        }

        string[] lines;

        try
        {
            lines = await File.ReadAllLinesAsync(location.File, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The snippet is a convenience: the location stays visible without it.
            return null;
        }

        // The file may have changed since the build.
        if (location.Line < 1 || location.Line > lines.Length)
        {
            return null;
        }

        if (located.Count == 0 && test.MethodName.Length > 0 && lines[location.Line - 1].Trim() == "{")
        {
            location = location with { Line = FindDeclaration(lines, location.Line, test.MethodName) };
        }

        var first = Math.Max(1, location.Line - LinesBefore);
        var last = Math.Min(lines.Length, location.Line + LinesAfter);

        return new SourceSnippet(location, first, RemoveIndentation(lines[(first - 1)..last]));
    }

    private static int FindDeclaration(string[] lines, int braceLine, string methodName)
    {
        for (var index = braceLine - 2; index >= Math.Max(0, braceLine - 1 - LinesBefore); index--)
        {
            var text = lines[index].AsSpan().Trim();
            if (text.ContainsAny(';', '{', '}'))
            {
                break;
            }

            var name = text.LastIndexOf(methodName, StringComparison.Ordinal);
            if (name > 0 && char.IsWhiteSpace(text[name - 1]) &&
                text[(name + methodName.Length)..].TrimStart().StartsWith("(", StringComparison.Ordinal))
            {
                return index + 1;
            }
        }

        return braceLine;
    }

    private static string[] RemoveIndentation(string[] lines)
    {
        for (var index = 0; index < lines.Length; index++)
        {
            lines[index] = lines[index].Replace("\t", "    ", StringComparison.Ordinal).TrimEnd();
        }

        var indentation = lines.Where(line => line.Length > 0).Select(line => line.Length - line.TrimStart().Length).DefaultIfEmpty(0).Min();

        return [.. lines.Select(line => line.Length == 0 ? line : line[indentation..])];
    }

    /// <summary>Matches "in C:\Tests.cs:line 12". The words are translated in some languages.</summary>
    [GeneratedRegex(@"\s\S+\s(?<file>(?:[A-Za-z]:[\\/]|/).+):\S+\s(?<line>\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex Location { get; }
}

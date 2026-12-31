using System.Text.Encodings.Web;
using System.Text.Json;

namespace TestUI.Presentation;

/// <summary>Where a line of a comparison comes from.</summary>
public enum DiffKind
{
    /// <summary>Both values.</summary>
    Same,

    /// <summary>The expected value only.</summary>
    Expected,

    /// <summary>The actual value only.</summary>
    Actual,
}

/// <summary>A line of a comparison. The part that differs is separate, to highlight it.</summary>
/// <param name="Kind">Where the line comes from.</param>
/// <param name="Start">Text before the difference.</param>
/// <param name="Changed">Text that differs from the matching line of the other value.</param>
/// <param name="End">Text after the difference.</param>
public sealed record DiffLine(DiffKind Kind, string Start, string Changed, string End)
{
    /// <summary>Shows the kind without a color.</summary>
    public string Marker => Kind switch
    {
        DiffKind.Expected => "\u2212",
        DiffKind.Actual => "+",
        _ => string.Empty,
    };
}

/// <summary>Compares two texts line by line.</summary>
public static class TextDiff
{
    // The comparison takes a time and a memory proportional to the product of the lengths.
    private const int MaxComparedLines = 1000;

    private static readonly JsonWriterOptions _jsonOptions = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Compares an expected and an actual value. JSON values are first written on several lines.</summary>
    public static IReadOnlyList<DiffLine> Compare(string expected, string actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        if (TryIndentJson(expected) is { } expectedJson && TryIndentJson(actual) is { } actualJson)
        {
            (expected, actual) = (expectedJson, actualJson);
        }

        var left = expected.ReplaceLineEndings("\n").Split('\n');
        var right = actual.ReplaceLineEndings("\n").Split('\n');
        var start = left.Zip(right).TakeWhile(pair => pair.First == pair.Second).Count();
        var end = left[start..].Reverse().Zip(right[start..].Reverse()).TakeWhile(pair => pair.First == pair.Second).Count();
        var lines = new List<DiffLine>(left.Length + right.Length);

        lines.AddRange(left[..start].Select(Same));
        AddChanges(lines, left[start..^end], right[start..^end]);
        lines.AddRange(left[^end..].Select(Same));

        return lines;
    }

    private static void AddChanges(List<DiffLine> lines, string[] left, string[] right)
    {
        if (left.Length > MaxComparedLines || right.Length > MaxComparedLines)
        {
            AddBlock(lines, left, right);
            return;
        }

        // Length of the longest common subsequence of the lines from a position to the end.
        var common = new int[left.Length + 1, right.Length + 1];

        for (var i = left.Length - 1; i >= 0; i--)
        {
            for (var j = right.Length - 1; j >= 0; j--)
            {
                common[i, j] = left[i] == right[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
            }
        }

        var (leftIndex, rightIndex) = (0, 0);

        while (leftIndex < left.Length || rightIndex < right.Length)
        {
            var (leftStart, rightStart) = (leftIndex, rightIndex);

            while ((leftIndex < left.Length || rightIndex < right.Length)
                && !(leftIndex < left.Length && rightIndex < right.Length && left[leftIndex] == right[rightIndex]))
            {
                if (rightIndex == right.Length || (leftIndex < left.Length && common[leftIndex + 1, rightIndex] >= common[leftIndex, rightIndex + 1]))
                {
                    leftIndex++;
                }
                else
                {
                    rightIndex++;
                }
            }

            AddBlock(lines, left[leftStart..leftIndex], right[rightStart..rightIndex]);

            if (leftIndex < left.Length)
            {
                lines.Add(Same(left[leftIndex]));
                leftIndex++;
                rightIndex++;
            }
        }
    }

    private static void AddBlock(List<DiffLine> lines, string[] left, string[] right)
    {
        // Lines can only be paired when no line was added or removed.
        var isPaired = left.Length == right.Length;

        lines.AddRange(left.Select((line, index) => Create(DiffKind.Expected, line, isPaired ? right[index] : null)));
        lines.AddRange(right.Select((line, index) => Create(DiffKind.Actual, line, isPaired ? left[index] : null)));
    }

    private static DiffLine Same(string line)
    {
        return new DiffLine(DiffKind.Same, line, string.Empty, string.Empty);
    }

    private static DiffLine Create(DiffKind kind, string line, string? other)
    {
        if (other is null)
        {
            return new DiffLine(kind, line, string.Empty, string.Empty);
        }

        var start = line.AsSpan().CommonPrefixLength(other);
        var maxEnd = Math.Min(line.Length, other.Length) - start;
        var end = 0;

        while (end < maxEnd && line[^(end + 1)] == other[^(end + 1)])
        {
            end++;
        }

        return new DiffLine(kind, line[..start], line[start..^end], line[^end..]);
    }

    private static string? TryIndentJson(string text)
    {
        var trimmed = text.AsSpan().Trim();

        if (trimmed.Length < 2 || trimmed[0] is not ('{' or '['))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            using var stream = new MemoryStream();

            using (var writer = new Utf8JsonWriter(stream, _jsonOptions))
            {
                document.WriteTo(writer);
            }

            return System.Text.Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

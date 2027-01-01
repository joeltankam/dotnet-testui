using System.Diagnostics.CodeAnalysis;

using TestUI.Contracts;

namespace TestUI.Presentation.Tree;

/// <summary>A word before the colon of a search term, such as <c>is</c> in <c>is:failed</c>.</summary>
/// <param name="Name">Short form.</param>
/// <param name="LongName">Long form, when there is one.</param>
/// <param name="Description">What the key filters, for people.</param>
/// <param name="Matches">Whether a test has the value.</param>
/// <param name="GetValues">The values that exist in the given tests, or all the possible ones.</param>
internal sealed record SearchKey(string Name, string? LongName, string Description, Func<TestNode, string, bool> Matches, Func<IEnumerable<TestNode>, IEnumerable<string>> GetValues);

/// <summary>The keys of the search box: the single source of truth for filtering and for suggestions.</summary>
internal static class SearchKeys
{
    private static readonly string[] _statuses = [.. new[]
    {
        TestStatus.Failed,
        TestStatus.Passed,
        TestStatus.Skipped,
        TestStatus.Running,
        TestStatus.Pending,
        TestStatus.Aborted,
        TestStatus.Inconclusive,
        TestStatus.NotRun,
    }.Select(status => status.ToString().ToLowerInvariant())];

    public static SearchKey Status { get; } = new("is", null, Strings.SearchKeyStatus, HasStatus, static _ => _statuses);

    public static IReadOnlyList<SearchKey> All { get; } =
    [
        Status,
        new("cat", "category", Strings.SearchKeyCategory, HasCategory, static tests => Distinct(tests.SelectMany(node => node.Test!.Categories))),
        new("class", null, Strings.SearchKeyClass, static (node, value) => Contains(node.Test!.ClassName, value), static tests => Distinct(tests.Select(node => node.Test!.ClassName))),
        new("ns", "namespace", Strings.SearchKeyNamespace, static (node, value) => Contains(node.Test!.Namespace, value), static tests => Distinct(tests.Select(node => node.Test!.Namespace))),
        new("proj", "project", Strings.SearchKeyProject, static (node, value) => Contains(node.ModuleName, value), static tests => Distinct(tests.Select(node => node.ModuleName))),
    ];

    private static readonly Dictionary<string, SearchKey> _byName = All
        .SelectMany(key => new[] { key.Name, key.LongName }.OfType<string>().Select(name => (Name: name, Key: key)))
        .ToDictionary(pair => pair.Name, pair => pair.Key, StringComparer.OrdinalIgnoreCase);

    public static bool TryGet(string name, [NotNullWhen(true)] out SearchKey? key)
    {
        return _byName.TryGetValue(name, out key);
    }

    /// <summary>Whether the text contains the value. A value with capitals also matches the beginnings of words, as CamelHumps does.</summary>
    public static bool Contains(string text, string value)
    {
        return text.Contains(value, StringComparison.OrdinalIgnoreCase) || (HasHumps(value) && MatchesHumps(text, 0, value, 0));
    }

    private static bool HasHumps(string value)
    {
        for (var index = 1; index < value.Length; index++)
        {
            if (char.IsUpper(value[index]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Each capital of the value starts a word of the text, so <c>CTI</c> finds <c>CartTotalIncludesTaxes</c>.</summary>
    private static bool MatchesHumps(string text, int textIndex, string value, int valueIndex)
    {
        if (valueIndex == value.Length)
        {
            return true;
        }

        var end = valueIndex + 1;

        while (end < value.Length && !char.IsUpper(value[end]))
        {
            end++;
        }

        var hump = value.AsSpan(valueIndex, end - valueIndex);

        for (var index = textIndex; index + hump.Length <= text.Length; index++)
        {
            if (IsWordStart(text, index) && text.AsSpan(index, hump.Length).Equals(hump, StringComparison.OrdinalIgnoreCase) && MatchesHumps(text, index + hump.Length, value, end))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsWordStart(string text, int index)
    {
        return index == 0 || char.IsUpper(text[index]) || !char.IsLetterOrDigit(text[index - 1]);
    }

    private static bool HasStatus(TestNode node, string value)
    {
        return Enum.TryParse<TestStatus>(value, ignoreCase: true, out var status) && node.Status == status;
    }

    private static bool HasCategory(TestNode node, string value)
    {
        return node.Test!.Categories.Any(category => Contains(category, value));
    }

    private static IEnumerable<string> Distinct(IEnumerable<string> values)
    {
        return values.Where(value => value.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
    }
}

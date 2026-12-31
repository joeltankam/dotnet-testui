using TestUI.Contracts;

namespace TestUI.Presentation.Tree;

/// <summary>
/// What the user typed in the search box. Every term must match. A term is a text, or a key and a value such as
/// <c>is:failed</c>. A minus sign excludes, quotes keep spaces, and a vertical bar separates alternatives.
/// </summary>
internal sealed class SearchQuery
{
    public static readonly SearchQuery Empty = new([]);

    private static readonly Dictionary<string, Func<TestNode, string, bool>> _keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["is"] = HasStatus,
        ["cat"] = HasCategory,
        ["category"] = HasCategory,
        ["class"] = static (node, value) => Contains(node.Test!.ClassName, value),
        ["ns"] = static (node, value) => Contains(node.Test!.Namespace, value),
        ["namespace"] = static (node, value) => Contains(node.Test!.Namespace, value),
        ["proj"] = static (node, value) => Contains(node.ModuleName, value),
        ["project"] = static (node, value) => Contains(node.ModuleName, value),
    };

    private readonly IReadOnlyList<Term> _terms;

    private SearchQuery(IReadOnlyList<Term> terms)
    {
        _terms = terms;
    }

    /// <summary>Whether everything matches.</summary>
    public bool IsEmpty => _terms.Count == 0;

    /// <summary>Whether the matches change with the results.</summary>
    public bool UsesStatus => _terms.Any(term => term.Matches == HasStatus);

    public static SearchQuery Parse(string text)
    {
        var terms = new List<Term>();

        foreach (var word in Split(text))
        {
            var isExcluded = word.Length > 1 && word[0] == '-';
            var term = isExcluded ? word[1..] : word;
            var colon = term.IndexOf(':', StringComparison.Ordinal);

            // An unknown key is a text: data rows can contain colons.
            if (colon > 0 && _keys.TryGetValue(term[..colon], out var matches))
            {
                var values = term[(colon + 1)..].Replace("\"", string.Empty, StringComparison.Ordinal).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                // The user is still typing.
                if (values.Length > 0)
                {
                    terms.Add(new Term(matches, values, isExcluded));
                }
            }
            else if (term.Trim('"') is { Length: > 0 } value)
            {
                terms.Add(new Term(static (node, value) => Contains(node.SearchText, value), [value], isExcluded));
            }
        }

        return terms.Count == 0 ? Empty : new SearchQuery(terms);
    }

    public bool Matches(TestNode node)
    {
        foreach (var term in _terms)
        {
            if (term.Values.Any(value => term.Matches(node, value)) == term.IsExcluded)
            {
                return false;
            }
        }

        return true;
    }

    private static bool Contains(string text, string value)
    {
        return text.Contains(value, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasStatus(TestNode node, string value)
    {
        return Enum.TryParse<TestStatus>(value, ignoreCase: true, out var status) && node.Status == status;
    }

    private static bool HasCategory(TestNode node, string value)
    {
        return node.Test!.Categories.Any(category => Contains(category, value));
    }

    /// <summary>Splits at spaces that are not between quotes.</summary>
    private static IEnumerable<string> Split(string text)
    {
        var start = 0;
        var isQuoted = false;

        for (var index = 0; index <= text.Length; index++)
        {
            if (index < text.Length && text[index] == '"')
            {
                isQuoted = !isQuoted;
            }

            if (index == text.Length || (char.IsWhiteSpace(text[index]) && !isQuoted))
            {
                if (index > start)
                {
                    yield return text[start..index];
                }

                start = index + 1;
            }
        }
    }

    private sealed record Term(Func<TestNode, string, bool> Matches, IReadOnlyList<string> Values, bool IsExcluded);
}

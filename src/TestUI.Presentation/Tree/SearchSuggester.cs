namespace TestUI.Presentation.Tree;

/// <summary>A completion offered while the user types in the search box.</summary>
/// <param name="Label">What to show, such as <c>is:</c> or <c>failed</c>.</param>
/// <param name="Description">What it filters, for keys.</param>
/// <param name="Text">The whole text of the search box after choosing it.</param>
/// <param name="IsKey">Whether it completes a key, so that the values are the next step.</param>
public sealed record SearchSuggestion(string Label, string Description, string Text, bool IsKey);

/// <summary>Completes the last word of the search box.</summary>
internal static class SearchSuggester
{
    private const int MaxValues = 8;

    public static IReadOnlyList<SearchSuggestion> Suggest(string text, IEnumerable<TestNode> tests)
    {
        var tokenStart = FindLastTokenStart(text);
        var token = text[tokenStart..];
        var sign = token.StartsWith('-') ? "-" : string.Empty;
        var before = text[..tokenStart] + sign;

        token = token[sign.Length..];

        var colon = token.IndexOf(':', StringComparison.Ordinal);

        return colon < 0 ? SuggestKeys(before, token) : SuggestValues(text, before, token, colon, tests);
    }

    private static List<SearchSuggestion> SuggestKeys(string before, string token)
    {
        var suggestions = new List<SearchSuggestion>();

        foreach (var key in SearchKeys.All)
        {
            var form = new[] { key.Name, key.LongName }.FirstOrDefault(name => name is not null && name.StartsWith(token, StringComparison.OrdinalIgnoreCase));

            if (form is not null)
            {
                suggestions.Add(new SearchSuggestion($"{form}:", key.Description, $"{before}{form}:", IsKey: true));
            }
        }

        return suggestions;
    }

    private static List<SearchSuggestion> SuggestValues(string text, string before, string token, int colon, IEnumerable<TestNode> tests)
    {
        if (!SearchKeys.TryGet(token[..colon], out var key))
        {
            return [];
        }

        var value = token[(colon + 1)..];
        var separator = value.LastIndexOf('|');
        var done = value[..(separator + 1)];
        var partial = value[(separator + 1)..].Trim('"');
        var used = done.Split('|', StringSplitOptions.RemoveEmptyEntries).Select(word => word.Trim('"')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates = key.GetValues(tests).Where(candidate => !used.Contains(candidate)).ToList();
        var suggestions = new List<SearchSuggestion>();

        foreach (var candidate in candidates.Where(candidate => candidate.StartsWith(partial, StringComparison.OrdinalIgnoreCase))
            .Concat(candidates.Where(candidate => !candidate.StartsWith(partial, StringComparison.OrdinalIgnoreCase) && SearchKeys.Contains(candidate, partial)))
            .Take(MaxValues))
        {
            var newText = $"{before}{token[..(colon + 1)]}{done}{Quote(candidate)} ";

            // Nothing to complete when the word is already whole.
            if (newText.TrimEnd() != text.TrimEnd())
            {
                suggestions.Add(new SearchSuggestion(candidate, string.Empty, newText, IsKey: false));
            }
        }

        return suggestions;
    }

    private static string Quote(string value)
    {
        return value.Any(character => char.IsWhiteSpace(character) || character == '|') ? $"\"{value}\"" : value;
    }

    private static int FindLastTokenStart(string text)
    {
        var start = 0;
        var isQuoted = false;

        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (char.IsWhiteSpace(text[index]) && !isQuoted)
            {
                start = index + 1;
            }
        }

        return start;
    }
}

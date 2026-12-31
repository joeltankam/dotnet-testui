using System.Text.RegularExpressions;

using TestUI.Contracts;

namespace TestUI.Engine.Sessions;

/// <summary>Finds the expected and actual values in a failure message. Few frameworks report them separately.</summary>
internal static partial class AssertionMessage
{
    /// <summary>Completes a result that has no expected and actual values.</summary>
    public static TestDetails AddComparison(TestDetails details)
    {
        if (details.Status is not TestStatus.Failed || details.Message is null || details.Expected is not null || details.Actual is not null)
        {
            return details;
        }

        var message = details.Message.ReplaceLineEndings("\n");
        var match = OnTwoLines.Match(message);

        if (!match.Success)
        {
            match = InBrackets.Match(message);
        }

        return match.Success ? details with { Expected = GetValue("expected"), Actual = GetValue("actual") } : details;

        string GetValue(string name)
        {
            var value = match.Groups[name].Value.Trim();

            // Frameworks write a text on one line, between quotes. Its lines are easier to compare.
            return value is ['"', .., '"'] ? EscapedCharacter.Replace(value, character => character.ValueSpan[1] switch
            {
                'n' => "\n",
                't' => "\t",
                'r' => string.Empty,
                _ => character.Value[1..],
            }) : value;
        }
    }

    /// <summary>
    /// Matches NUnit ("Expected: 3" above "But was:  2"), xUnit and MSTest ("Expected: 3" above "Actual: 2"). xUnit can draw an arrow between
    /// the two lines.
    /// </summary>
    [GeneratedRegex(@"^[ \t]*Expected:(?<expected>.*)\n(?:[ \t]*[\u2191\u2193].*\n)?[ \t]*(?:But was|Actual):(?<actual>.*)$", RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex OnTwoLines { get; }

    [GeneratedRegex(@"\\[\\nrt""]", RegexOptions.CultureInvariant)]
    private static partial Regex EscapedCharacter { get; }

    /// <summary>Matches older versions of MSTest: "Expected:&lt;3&gt;. Actual:&lt;2&gt;.".</summary>
    [GeneratedRegex(@"Expected:<(?<expected>.*?)>\.\s+Actual:<(?<actual>.*?)>\.", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex InBrackets { get; }
}

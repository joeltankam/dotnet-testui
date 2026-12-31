namespace TestUI.Presentation.Tests;

[TestFixture(TestOf = typeof(TextDiff))]
internal sealed class TextDiffTests
{
    [Test]
    public void Compare_ShouldSeparateThePartThatDiffers_WhenALineChanged()
    {
        var lines = TextDiff.Compare("Order\nTotal 9.45 EUR", "Order\nTotal 10.50 EUR");

        Assert.That(lines, Is.EqualTo(new[]
        {
            new DiffLine(DiffKind.Same, "Order", string.Empty, string.Empty),
            new DiffLine(DiffKind.Expected, "Total ", "9.45", " EUR"),
            new DiffLine(DiffKind.Actual, "Total ", "10.50", " EUR"),
        }));
    }

    [Test]
    public void Compare_ShouldFindTheCommonLines_WhenLinesWereAddedAndRemoved()
    {
        Assert.That(Describe(TextDiff.Compare("a\nb\nc\nd", "a\nc\nx\ny\nd")), Is.EqualTo(new[] { " a", "\u2212b", " c", "+x", "+y", " d" }));
    }

    [TestCase("aa", "aaa")]
    [TestCase("aba", "aa")]
    [TestCase("", "a")]
    public void Compare_ShouldNotCountTheSameCharacterTwice(string expected, string actual)
    {
        var lines = TextDiff.Compare(expected, actual);

        Assert.That(lines.Select(line => line.Start + line.Changed + line.End), Is.EqualTo(new[] { expected, actual }));
    }

    [Test]
    public void Compare_ShouldIndentJson_WhenBothValuesAreJson()
    {
        var lines = TextDiff.Compare("""{"id":1,"name":"é"}""", """{"id":2,"name":"é"}""");

        Assert.That(Describe(lines), Is.EqualTo(new[] { " {", "\u2212  \"id\": 1,", "+  \"id\": 2,", "   \"name\": \"é\"", " }" }));
    }

    private static IEnumerable<string> Describe(IEnumerable<DiffLine> lines)
    {
        return lines.Select(line => $"{(line.Kind is DiffKind.Same ? " " : line.Marker)}{line.Start}{line.Changed}{line.End}");
    }
}

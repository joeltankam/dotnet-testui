using TestUI.Contracts;
using TestUI.Engine.Sessions;

namespace TestUI.Engine.Tests;

[TestFixture(TestOf = typeof(SourceReader))]
internal sealed class SourceReaderTests
{
    private static readonly TestDescriptor _test = new(new TestKey(new ModuleKey("Tests"), "1"), "Area") { MethodName = "Area" };

    private string _file = null!;

    [SetUp]
    public async Task CreateFileAsync()
    {
        _file = Path.Combine(Directory.CreateTempSubdirectory("testui-tests-").FullName, "Circle Tests.cs");
        await File.WriteAllLinesAsync(_file, Enumerable.Range(1, 30).Select(line => $"    line {line}"));
    }

    [TearDown]
    public void DeleteFile()
    {
        Directory.Delete(Path.GetDirectoryName(_file)!, recursive: true);
    }

    [Test]
    public void ReadStackTrace_ShouldLocateTheFramesOfExistingFiles()
    {
        var lines = SourceReader.ReadStackTrace($"   at Circle.Area() in {_file}:line 12\r\n   at System.Lazy.Create()\r\n   at Other.Run() in /_/missing.cs:line 3");

        Assert.That(lines.Select(line => line.Location), Is.EqualTo(new[] { new SourceLocation(_file, 12), null, null }));
        Assert.That(lines[1].Text, Is.EqualTo("at System.Lazy.Create()"));
    }

    [Test]
    public void ReadStackTrace_ShouldLocateFrames_WhenTheirWordsAreTranslated()
    {
        var lines = SourceReader.ReadStackTrace($"   à Circle.Area() dans {_file}:ligne 12");

        Assert.That(lines.Single().Location, Is.EqualTo(new SourceLocation(_file, 12)));
    }

    [Test]
    public async Task ReadSnippetAsync_ShouldShowTheLineOfTheTest_WhenAHelperFailed()
    {
        var stackTrace = SourceReader.ReadStackTrace($"at Helper.Check() in {_file}:line 2\nat Circle.Area() in {_file}:line 20");

        var snippet = await SourceReader.ReadSnippetAsync(_test, stackTrace, CancellationToken.None);

        Assert.That(snippet!.Location.Line, Is.EqualTo(20));
        Assert.That(snippet.FirstLine, Is.EqualTo(14));
        Assert.That(snippet.Lines, Has.Count.EqualTo(10));
        Assert.That(snippet.Lines[0], Is.EqualTo("line 14"));
    }

    [Test]
    public async Task ReadSnippetAsync_ShouldShowTheTest_WhenItHasNoStackTrace()
    {
        var snippet = await SourceReader.ReadSnippetAsync(_test with { Location = new SourceLocation(_file, 1) }, [], CancellationToken.None);

        Assert.That(snippet!.Lines[0], Is.EqualTo("line 1"));
    }

    [TestCase(false, 2)]
    [TestCase(true, 5)]
    public async Task ReadSnippetAsync_ShouldHighlightTheDeclarationOnly_WhenUsingTheTestLocation(bool hasFrame, int expectedLine)
    {
        await File.WriteAllLinesAsync(_file, ["[Test]", "public void Area(", "    int radius)", "{", "    Assert.Fail();", "}"]);
        var stack = hasFrame ? SourceReader.ReadStackTrace($"at Circle.Area() in {_file}:line 5") : [];

        var snippet = await SourceReader.ReadSnippetAsync(_test with { Location = new SourceLocation(_file, 4) }, stack, CancellationToken.None);

        Assert.That(snippet!.Location.Line, Is.EqualTo(expectedLine));
    }

    [Test]
    public async Task ReadSnippetAsync_ShouldReturnNothing_WhenTheFileIsShorterThanDuringTheBuild()
    {
        var snippet = await SourceReader.ReadSnippetAsync(_test with { Location = new SourceLocation(_file, 31) }, [], CancellationToken.None);

        Assert.That(snippet, Is.Null);
    }
}

using TestUI.Contracts;

namespace TestUI.Hosting.Tests;

[TestFixture(TestOf = typeof(CodeEditorLauncher))]
internal sealed class CodeEditorLauncherTests
{
    [TestCase("vscode", ExpectedResult = "--goto|/src/My Tests.cs:12")]
    [TestCase("rider", ExpectedResult = "--line|12|/src/My Tests.cs")]
    [TestCase("visualstudio", ExpectedResult = "/Edit|/src/My Tests.cs|/Command|Edit.GoTo 12")]
    public string GetArguments_ShouldPointToTheLine(string editor)
    {
        return string.Join('|', CodeEditorLauncher.GetArguments(editor, new SourceLocation("/src/My Tests.cs", 12)));
    }

    [TestCase("TERM_PROGRAM=vscode", ExpectedResult = "vscode")]
    [TestCase("TERM_PROGRAM=vscode;TERM_PROGRAM_VERSION=1.99.0-insider", ExpectedResult = "vscode-insiders")]
    [TestCase("TERMINAL_EMULATOR=JetBrains-JediTerm", ExpectedResult = "rider")]
    [TestCase("TERM_PROGRAM=Apple_Terminal", ExpectedResult = null)]
    public string? GetHostingEditor_ShouldRecognizeTheTerminal(string environment)
    {
        var variables = environment.Split(';').Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => pair[1]);

        return CodeEditorLauncher.GetHostingEditor(variables.GetValueOrDefault);
    }

    [Test]
    public async Task FindEditorsAsync_ShouldAlwaysOfferTheDefaultApp()
    {
        var editors = await new CodeEditorLauncher().FindEditorsAsync();

        TestContext.Out.WriteLine(string.Join(", ", editors));
        Assert.That(editors[^1].Id, Is.EqualTo(CodeEditorLauncher.DefaultApp));
    }
}

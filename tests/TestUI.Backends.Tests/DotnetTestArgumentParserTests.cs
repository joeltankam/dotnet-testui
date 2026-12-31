using TestUI.Backends.Arguments;
using TestUI.Engine;

namespace TestUI.Backends.Tests;

[TestFixture(TestOf = typeof(DotnetTestArgumentParser))]
internal sealed class DotnetTestArgumentParserTests
{
    private string _directory = string.Empty;

    [SetUp]
    public void CreateProject()
    {
        _directory = Directory.CreateTempSubdirectory("testui-tests-").FullName;
        File.WriteAllText(Path.Combine(_directory, "Tests.csproj"), string.Empty);
    }

    [TearDown]
    public void DeleteProject()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public void Parse_ShouldOpenTheProjectOfTheDirectory_WhenThereAreNoArguments()
    {
        var plan = Parse();

        Assert.That(plan.Sources, Is.EqualTo(new[] { Path.Combine(_directory, "Tests.csproj") }));
        Assert.That(plan.Options.Build, Is.True);
        Assert.That(plan.Options.HasFilter, Is.False);
    }

    [TestCase("Tests.csproj")]
    [TestCase("--project", "Tests.csproj")]
    [TestCase("--project=Tests.csproj")]
    [TestCase(".")]
    [TestCase("--filter", "Name=A", "Tests.csproj")]
    [TestCase("--coverage", "Tests.csproj")]
    public void Parse_ShouldFindTheSource_WhereverItIs(params string[] arguments)
    {
        Assert.That(Parse(arguments).Sources, Is.EqualTo(new[] { Path.Combine(_directory, "Tests.csproj") }));
    }

    [TestCase("-c", "Release")]
    [TestCase("--configuration", "Release")]
    [TestCase("--configuration=Release")]
    [TestCase("-p:Configuration=Release")]
    [TestCase("--property:Configuration=Release")]
    public void Parse_ShouldUseTheConfigurationToReadProjects_HoweverItIsWritten(params string[] arguments)
    {
        var options = Parse(arguments).Options;

        Assert.That(options.ProjectProperties["Configuration"], Is.EqualTo("Release"));
        Assert.That(options.BuildArguments, Is.Not.Empty);
        Assert.That(options.ApplicationArguments, Is.Empty);
    }

    [Test]
    public void Parse_ShouldSeparateFilters_FromOtherApplicationArguments()
    {
        var options = Parse("--filter", "Name=A", "--report-trx", "--", "--filter-class", "A", "B", "--timeout", "10s").Options;

        Assert.That(string.Join(' ', options.FilterArguments), Is.EqualTo("--filter Name=A --filter-class A B"));
        Assert.That(string.Join(' ', options.ApplicationArguments), Is.EqualTo("--report-trx --timeout 10s"));
        Assert.That(options.HasFilter, Is.True);
    }

    [Test]
    public void Parse_ShouldOpenADirectory_WhenItFollowsAFilter()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_directory, "inner")).FullName;
        File.WriteAllText(Path.Combine(directory, "Inner.csproj"), string.Empty);

        var plan = Parse("--filter", "Name~A", "inner");

        Assert.That(plan.Sources, Is.EqualTo(new[] { Path.Combine(directory, "Inner.csproj") }));
        Assert.That(string.Join(' ', plan.Options.FilterArguments), Is.EqualTo("--filter Name~A"));
    }

    [TestCase("--treenode-filter", "/*/*/A/*")]
    [TestCase("--", "--treenode-filter", "/*/*/A/*")]
    public void Parse_ShouldKeepTheTreeFilterApart(params string[] arguments)
    {
        var options = Parse(arguments).Options;

        Assert.That(options.TreeFilter, Is.EqualTo("/*/*/A/*"));
        Assert.That(options.ApplicationArguments, Is.Empty);
    }

    [Test]
    public void Parse_ShouldIgnoreTerminalOptions()
    {
        var options = Parse("--no-ansi", "--output", "Detailed", "--no-progress").Options;

        Assert.That(options.ApplicationArguments, Is.Empty);
        Assert.That(options.SdkArguments, Is.Empty);
    }

    [Test]
    public void Parse_ShouldReadTheOtherOptions()
    {
        var options = Parse("--no-build", "--list-tests", "json", "-f", "net10.0", "-e", "A=B=C", "--max-parallel-test-modules", "2", "--device", "x").Options;

        Assert.That(options.Build, Is.False);
        Assert.That(options.DiscoverOnly, Is.True);
        Assert.That(options.TargetFramework, Is.EqualTo("net10.0"));
        Assert.That(options.Environment["A"], Is.EqualTo("B=C"));
        Assert.That(options.MaxParallelModules, Is.EqualTo(2));
        Assert.That(string.Join(' ', options.SdkArguments), Is.EqualTo("--device x"));
        Assert.That(options.ApplicationArguments, Is.Empty);
    }

    [Test]
    public void Parse_ShouldKeepOriginalArguments_WithoutTheSource()
    {
        var options = Parse("Tests.csproj", "-c", "Release", "--filter", "Name=A").Options;

        Assert.That(string.Join(' ', options.OriginalArguments), Is.EqualTo("-c Release --filter Name=A"));
    }

    [TestCase("Missing.csproj")]
    [TestCase("--project")]
    [TestCase("--max-parallel-test-modules", "none")]
    [TestCase("-e", "NAME")]
    [TestCase("--test-modules", "**/*.dll")]
    public void Parse_ShouldExplain_WhenArgumentsAreInvalid(params string[] arguments)
    {
        Assert.That(() => Parse(arguments), Throws.ArgumentException);
    }

    [Test]
    public void Parse_ShouldExplain_WhenTheDirectoryIsAmbiguous()
    {
        File.WriteAllText(Path.Combine(_directory, "Other.csproj"), string.Empty);

        Assert.That(() => Parse(), Throws.ArgumentException.With.Message.Contains("several"));
    }

    private LaunchPlan Parse(params string[] arguments)
    {
        return new DotnetTestArgumentParser().Parse(_directory, arguments);
    }
}

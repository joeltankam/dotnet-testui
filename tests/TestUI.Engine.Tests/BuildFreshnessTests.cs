using TestUI.Contracts;
using TestUI.Engine.Workspaces;

namespace TestUI.Engine.Tests;

[TestFixture(TestOf = typeof(BuildFreshness))]
internal sealed class BuildFreshnessTests
{
    private static readonly DateTime _built = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    private string _directory = null!;
    private TestModule _module = null!;

    [SetUp]
    public void CreateProject()
    {
        _directory = Directory.CreateTempSubdirectory("testui-tests-").FullName;
        var project = Path.Combine(_directory, "Tests.csproj");
        var assembly = Path.Combine(_directory, "bin", "Tests.dll");
        Write(project, _built.AddHours(-1));
        Write(assembly, _built);
        _module = new TestModule(new ModuleKey("Tests"), "Tests", TestPlatform.TestingPlatform, assembly, project, null);
    }

    [TearDown]
    public void DeleteProject()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public void IsOutOfDate_ShouldBeTrue_WhenASourceIsNewerThanTheAssembly()
    {
        Write(Path.Combine(_directory, "Sub", "Circle.cs"), _built.AddMinutes(1));

        Assert.That(BuildFreshness.IsOutOfDate(_module), Is.True);
    }

    [TestCase("obj", "Generated.cs")]
    [TestCase("Sub", "notes.txt")]
    [TestCase("Sub", "Older.cs")]
    public void IsOutOfDate_ShouldBeFalse_WhenNoSourceIsNewer(string folder, string file)
    {
        var time = file.StartsWith("Older", StringComparison.Ordinal) ? _built.AddMinutes(-1) : _built.AddMinutes(1);
        Write(Path.Combine(_directory, folder, file), time);

        Assert.That(BuildFreshness.IsOutOfDate(_module), Is.False);
    }

    [Test]
    public void IsOutOfDate_ShouldBeFalse_WhenTheAssemblyWasOpenedDirectly()
    {
        Write(Path.Combine(_directory, "Circle.cs"), _built.AddMinutes(1));

        Assert.That(BuildFreshness.IsOutOfDate(_module with { ProjectPath = null }), Is.False);
    }

    private static void Write(string path, DateTime time)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Empty);
        File.SetLastWriteTimeUtc(path, time);
    }
}

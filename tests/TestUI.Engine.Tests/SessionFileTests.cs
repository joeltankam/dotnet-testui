using TestUI.Contracts;
using TestUI.Engine.Sessions;

namespace TestUI.Engine.Tests;

[TestFixture(TestOf = typeof(SessionFile))]
internal sealed class SessionFileTests
{
    private string _folder = null!;

    [SetUp]
    public void CreateFolder()
    {
        _folder = Directory.CreateTempSubdirectory("testui-tests-").FullName;
    }

    [TearDown]
    public void DeleteFolder()
    {
        Directory.Delete(_folder, recursive: true);
    }

    [Test]
    public async Task ReadAsync_ShouldMovePaths_WhenTheFileMovedWithItsSources()
    {
        var first = Path.Combine(_folder, "first");
        var second = Path.Combine(_folder, "second");
        Directory.CreateDirectory(first);
        Directory.CreateDirectory(second);
        var test = new TestDescriptor(new TestKey(new ModuleKey(Path.Combine(first, "bin", "Tests.dll") + "|net10.0"), "A"), "A")
        {
            Location = new SourceLocation(Path.Combine(first, "Tests.cs"), 12),
        };
        var outside = Path.Combine(_folder, "other.sln");
        var saved = new SessionFile("Saved", SessionOptions.Default, [Path.Combine(first, "Tests.sln"), outside], [new TestDetails(test, TestStatus.Passed)]);

        await SessionFile.WriteAsync(Path.Combine(first, "saved.testuisession"), saved, CancellationToken.None);
        File.Move(Path.Combine(first, "saved.testuisession"), Path.Combine(second, "saved.testuisession"));
        var read = await SessionFile.ReadAsync(Path.Combine(second, "saved.testuisession"), CancellationToken.None);

        Assert.That(read.Sources, Is.EqualTo(new[] { Path.Combine(second, "Tests.sln"), outside }));
        Assert.That(read.Results.Single().Test.Key.Module.Value, Is.EqualTo(Path.Combine(second, "bin", "Tests.dll") + "|net10.0"));
        Assert.That(read.Results.Single().Test.Location, Is.EqualTo(new SourceLocation(Path.Combine(second, "Tests.cs"), 12)));
    }

    [Test]
    public async Task ReadAsync_ShouldReject_WhenTheFileIsNotASession()
    {
        var path = Path.Combine(_folder, "broken.testuisession");
        await File.WriteAllTextAsync(path, "<xml />");

        Assert.That(() => SessionFile.ReadAsync(path, CancellationToken.None), Throws.TypeOf<InvalidDataException>());
    }
}

using TestUI.Presentation;

namespace TestUI.Hosting.Tests;

[TestFixture(TestOf = typeof(SettingsStore))]
internal sealed class SettingsStoreTests
{
    private string _folder = null!;

    private string File => Path.Combine(_folder, "TestUI", "settings.json");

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
    public void Load_ShouldReturnTheDefaults_WhenNothingWasSaved()
    {
        Assert.That(new SettingsStore(File).Load().Theme, Is.EqualTo(AppTheme.System));
    }

    [Test]
    public void Load_ShouldReturnTheDefaults_WhenTheFileIsBroken()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, "{ \"theme\": 12, ");

        Assert.That(new SettingsStore(File).Load().RecentFiles, Is.Empty);
    }

    [Test]
    public void Load_ShouldUseTheDefaults_WhenPropertiesAreMissing()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, "{}");

        Assert.That(new SettingsStore(File).Load().RecentFiles, Is.Empty);
    }

    [Test]
    public void Update_ShouldKeepTheChangesOfOtherWindows()
    {
        var first = new SettingsStore(File);
        var second = new SettingsStore(File);

        first.Update(settings => settings with { RecentFiles = ["a.slnx"], Window = new WindowSize(800, 600, true) });
        second.Update(settings => settings with { Theme = AppTheme.Dark });

        var saved = first.Load();
        Assert.That(saved.Theme, Is.EqualTo(AppTheme.Dark));
        Assert.That(saved.RecentFiles, Is.EqualTo(new[] { "a.slnx" }));
        Assert.That(saved.Window, Is.EqualTo(new WindowSize(800, 600, true)));
        Assert.That(Directory.GetFiles(Path.GetDirectoryName(File)!), Has.Length.EqualTo(1));
    }
}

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
    public void FindSessions_ShouldFindTheSessionsOfTheSameSourceOnly()
    {
        var store = new SettingsStore(File);
        var source = Path.Combine(_folder, "Shop.slnx");
        var saved = store.GetSessionFile(source, "first");
        System.IO.File.WriteAllText(saved, "{}");
        System.IO.File.WriteAllText(store.GetSessionFile(Path.Combine(_folder, "Other.slnx"), "second"), "{}");

        var found = store.FindSessions(source);
        store.DeleteSession(saved);

        Assert.That(found, Is.EqualTo(new[] { saved }));
        Assert.That(store.FindSessions(source), Is.Empty);
    }

    [Test]
    public void Update_ShouldNotEraseTheSettings_WhenTheFileCannotBeRead()
    {
        var store = new SettingsStore(File);
        store.Update(settings => settings with { RecentFiles = ["a.slnx"] });

        using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.That(() => store.Update(settings => settings with { Theme = AppTheme.Dark }), Throws.Nothing);
        }

        Assert.That(store.Load().RecentFiles, Is.EqualTo(new[] { "a.slnx" }));
    }

    [Test]
    public void Update_ShouldKeepACopy_WhenTheFileIsBroken()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, "{ \"theme\": dark }");

        new SettingsStore(File).Update(settings => settings with { Theme = AppTheme.Dark });

        Assert.That(new SettingsStore(File).Load().Theme, Is.EqualTo(AppTheme.Dark));
        Assert.That(System.IO.File.ReadAllText($"{File}.invalid"), Does.Contain("dark }"));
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

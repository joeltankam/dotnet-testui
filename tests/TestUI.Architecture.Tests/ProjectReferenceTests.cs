using System.Xml.Linq;

namespace TestUI.Architecture.Tests;

/// <summary>Keeps the references between projects as docs/architecture.md describes them.</summary>
[TestFixture]
internal sealed class ProjectReferenceTests
{
    private static readonly Dictionary<string, string[]> _allowed = new()
    {
        ["TestUI.Contracts"] = [],
        ["TestUI.Engine"] = ["TestUI.Contracts"],
        ["TestUI.Backends"] = ["TestUI.Collector", "TestUI.Engine", "TestUI.Relay", "TestUI.TestLogger"],
        ["TestUI.Presentation"] = ["TestUI.Contracts"],
        ["TestUI.Hosting"] = ["TestUI.Backends", "TestUI.Contracts", "TestUI.Engine", "TestUI.Presentation"],
        ["TestUI.Avalonia"] = ["TestUI.Hosting"],
        ["TestUI.WinUI"] = ["TestUI.Hosting"],
        ["TestUI.Tool"] = ["TestUI.Hosting"],
        ["TestUI.Relay"] = [],
        ["TestUI.TestLogger"] = [],
        ["TestUI.Collector"] = [],
    };

    [Test]
    public void ProjectReferences_ShouldFollowTheArchitecture()
    {
        var projects = Directory.EnumerateFiles(FindSourceDirectory(), "*.csproj", SearchOption.AllDirectories).ToList();
        var violations = projects.SelectMany(project =>
        {
            var name = Path.GetFileNameWithoutExtension(project);

            return XDocument.Load(project).Descendants("ProjectReference")
                .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', '/')))
                .Where(reference => !_allowed.GetValueOrDefault(name, []).Contains(reference))
                .Select(reference => $"{name} -> {reference}");
        });

        Assert.That(projects, Is.Not.Empty);
        Assert.That(projects.Select(Path.GetFileNameWithoutExtension), Is.SubsetOf(_allowed.Keys));
        Assert.That(violations, Is.Empty);
    }

    private static string FindSourceDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TestUI.slnx")))
            {
                return Path.Combine(directory.FullName, "src");
            }
        }

        throw new InvalidOperationException("The repository was not found.");
    }
}

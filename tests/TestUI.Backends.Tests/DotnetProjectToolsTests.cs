using System.Text.Json;

using TestUI.Backends.Projects;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.Tests;

[Category("Integration")]
[TestFixture(TestOf = typeof(DotnetProjectTools))]
internal sealed class DotnetProjectToolsTests
{
    [Test]
    public async Task FindModulesAsync_ShouldFindEveryTestProject_WhenTheSourceIsASolution()
    {
        var modules = await FindAsync(Samples.Solution);

        Assert.That(modules.Select(found => found.Name), Is.EquivalentTo(new[] { "MSTestSample", "NUnitSample", "TUnitSample", "XunitSample" }));
        Assert.That(modules.Select(found => found.Platform), Is.All.EqualTo(TestPlatform.TestingPlatform));
        Assert.That(modules.Select(found => found.AssemblyPath), Is.All.Exist);
    }

    [Test]
    public async Task FindModulesAsync_ShouldRecognizeVSTest()
    {
        var modules = await FindAsync(Samples.VSTestProject);

        Assert.That(modules.Single().Platform, Is.EqualTo(TestPlatform.VSTest));
    }

    [Test]
    public async Task FindModulesAsync_ShouldOnlyFindProjectsIncludedInASolutionFilter()
    {
        var directory = Directory.CreateTempSubdirectory("testui-tests-");

        try
        {
            var filter = Path.Combine(directory.FullName, "Filtered.slnf");
            var definition = new
            {
                solution = new { path = Path.GetRelativePath(directory.FullName, Samples.Solution), projects = new[] { @"NUnitSample\NUnitSample.csproj" } },
            };
            await File.WriteAllTextAsync(filter, JsonSerializer.Serialize(definition));

            var modules = await FindAsync(filter);

            Assert.That(modules.Select(module => module.Name), Is.EqualTo(new[] { "NUnitSample" }));

            await File.WriteAllTextAsync(filter, """{"solution": {"path": null}}""");
            Assert.That(() => FindAsync(filter), Throws.TypeOf<ProjectToolsException>().With.Message.Contains("Could not read solution filter"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestCase("NUnitSample", TestPlatform.TestingPlatform)]
    [TestCase("VSTestSample", TestPlatform.VSTest)]
    public async Task FindModulesAsync_ShouldRecognizeThePlatform_WhenTheSourceIsAnAssembly(string sample, TestPlatform expected)
    {
        var project = await Samples.FindAsync(sample);

        var modules = await FindAsync(project.AssemblyPath);

        Assert.That(modules.Single().Platform, Is.EqualTo(expected));
        Assert.That(modules.Single().ProjectPath, Is.Null);
    }

    [Test]
    public void FindModulesAsync_ShouldExplain_WhenTheAssemblyHasNoTests()
    {
        Assert.That(() => FindAsync(typeof(DotnetProjectTools).Assembly.Location), Throws.TypeOf<ProjectToolsException>());
    }

    [Test]
    public async Task FindModulesAsync_ShouldFindTheOtherProjects_WhenOneIsBroken()
    {
        var directory = Directory.CreateTempSubdirectory("testui-tests-").FullName;

        try
        {
            var solution = Path.Combine(directory, "Tests.slnx");
            await File.WriteAllTextAsync(Path.Combine(directory, "Broken.csproj"), """<Project Sdk="Missing.Sdk/1.0.0" />""");
            await File.WriteAllTextAsync(solution, $"""<Solution><Project Path="Broken.csproj" /><Project Path="{Path.Combine(Samples.Directory, "NUnitSample", "NUnitSample.csproj")}" /></Solution>""");
            var found = new List<TestModule>();

            async Task FindAllAsync()
            {
                await foreach (var testModule in new DotnetProjectTools().FindModulesAsync(solution, TestOptions.Default, CancellationToken.None))
                {
                    found.Add(testModule);
                }
            }

            Assert.That(FindAllAsync, Throws.TypeOf<ProjectToolsException>().With.Message.Contains("Broken.csproj"));
            Assert.That(found.Select(testModule => testModule.Name), Is.EqualTo(new[] { "NUnitSample" }));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Test]
    public async Task BuildAsync_ShouldReportErrors_WhenTheProjectIsBroken()
    {
        var directory = Directory.CreateTempSubdirectory("testui-tests-").FullName;

        try
        {
            var project = Path.Combine(directory, "Broken.csproj");
            await File.WriteAllTextAsync(project, """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
            await File.WriteAllTextAsync(Path.Combine(directory, "Broken.cs"), "class {");
            var log = new RecordingSink();

            var succeeded = await new DotnetProjectTools().BuildAsync(project, TestOptions.Default, log, CancellationToken.None);

            Assert.That(succeeded, Is.False);
            // macOS reports the temp folder through its real path, /private/var instead of /var.
            Assert.That(log.ToString(), Does.Contain("error CS").And.Match(@"@ \S*[\\/]Broken\.cs:1"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<List<TestModule>> FindAsync(string source)
    {
        var modules = new List<TestModule>();

        await foreach (var found in new DotnetProjectTools().FindModulesAsync(source, TestOptions.Default, CancellationToken.None))
        {
            modules.Add(found);
        }

        return modules;
    }
}

using TestUI.Backends.Projects;
using TestUI.Backends.VSTest;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.Tests;

[Category("Integration")]
[TestFixture(TestOf = typeof(VSTestBackend))]
internal sealed class VSTestBackendTests
{
    private const string SpecialName = "Say(\"hi; 100% & (more) | a=b\")";

    private string _directory = string.Empty;
    private TestModule _module = null!;

    [OneTimeSetUp]
    public async Task BuildProjectAsync()
    {
        _directory = Directory.CreateTempSubdirectory("testui-tests-").FullName;
        var project = Path.Combine(_directory, "Special.csproj");
        File.Copy(Samples.VSTestProject, project);
        await File.WriteAllTextAsync(Path.Combine(_directory, "Directory.Build.props"), "<Project><PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><IsTestProject>true</IsTestProject></PropertyGroup></Project>");
        await File.WriteAllTextAsync(Path.Combine(_directory, "SpecialTests.cs"), """
            using NUnit.Framework;

            public class SpecialTests
            {
                [TestCase("hi; 100% & (more) | a=b")]
                [TestCase("other")]
                public void Say(string text)
                {
                }

                [Test]
                [Explicit]
                public void Crash()
                {
                    Environment.FailFast("Crashed on purpose");
                }
            }
            """);
        var log = new RecordingSink();
        Assert.That(await new DotnetProjectTools().BuildAsync(project, TestOptions.Default, log, CancellationToken.None), Is.True, log.ToString);

        await foreach (var found in new DotnetProjectTools().FindModulesAsync(project, TestOptions.Default, CancellationToken.None))
        {
            _module = found;
        }
    }

    [OneTimeTearDown]
    public void DeleteProject()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Test]
    public async Task RunAsync_ShouldRunASelectedTest_WhenItsNameHasSpecialCharacters()
    {
        var sink = await RunAsync(SpecialName);

        Assert.That(sink.Results.Keys, Is.EqualTo(new[] { SpecialName }));
        Assert.That(sink.Results[SpecialName].Status, Is.EqualTo(TestStatus.Passed));
    }

    [Test]
    public void RunAsync_ShouldReportACrash()
    {
        Assert.That(() => RunAsync("Crash"), Throws.TypeOf<TestProcessException>());
    }

    private async Task<RecordingSink> RunAsync(string name)
    {
        var discovery = new RecordingSink();
        await new VSTestBackend().DiscoverAsync(_module, TestOptions.Default, discovery, CancellationToken.None);
        var selected = discovery.Tests.Select(details => details.Test).Single(test => test.DisplayName == name);
        var sink = new RecordingSink();
        await new VSTestBackend().RunAsync(new BackendRunRequest(_module, TestOptions.Default, [selected], ApplyFilters: false), sink, default);

        return sink;
    }
}

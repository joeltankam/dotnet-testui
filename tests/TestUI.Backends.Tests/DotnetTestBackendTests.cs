using TestUI.Backends.Relay;
using TestUI.Backends.VSTest;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.Tests;

/// <summary>Runs the backends that start <c>dotnet test</c>. They must behave the same.</summary>
[Category("Integration")]
[TestFixture(typeof(VSTestBackend), "VSTestSample")]
[TestFixture(typeof(RelayBackend), "NUnitSample")]
internal sealed class DotnetTestBackendTests<TBackend>(string sample)
    where TBackend : ITestBackend, new()
{
    private TestModule _module = null!;

    [OneTimeSetUp]
    public async Task FindModuleAsync()
    {
        _module = await Samples.FindAsync(sample);
    }

    [Test]
    public async Task DiscoverAsync_ShouldDescribeEveryTest()
    {
        var tests = await DiscoverAsync();

        Assert.That(tests.Select(test => test.MethodName), Is.EquivalentTo(new[] { "Area", "Area", "Slow", "Ignored" }));
        Assert.That(tests.Select(test => test.Namespace), Is.All.EqualTo("Samples.Shapes"));
        Assert.That(tests.Select(test => test.ClassName), Is.All.EqualTo("CircleTests"));
        Assert.That(tests.Select(test => Path.GetFileName(test.Location?.File)), Is.All.EqualTo("CircleTests.cs"));
    }

    [Test]
    public async Task RunAsync_ShouldReportProgressAndResults()
    {
        var sink = new RecordingSink();

        await RunAsync(sink);

        var slow = sink.Results["Slow"];
        var failed = sink.Results["Area(2,3)"];
        Assert.That(sink.Results.Values.Select(details => details.Status), Is.EquivalentTo(new[] { TestStatus.Passed, TestStatus.Passed, TestStatus.Failed, TestStatus.Skipped }));
        Assert.That(sink.Tests.Select(details => (details.Test.DisplayName, details.Status)), Does.Contain(("Slow", TestStatus.Running)));
        Assert.That(slow.StandardOutput, Does.Contain("Output of a slow test"));
        Assert.That(slow.Duration, Is.GreaterThan(TimeSpan.FromMilliseconds(900)));
        Assert.That(failed.Message, Does.Contain("Expected: 3"));
        Assert.That(failed.StackTrace, Does.Contain("CircleTests.cs"));
        Assert.That(sink.Processes.First().ProcessId, Is.Positive);
    }

    [Test]
    public async Task RunAsync_ShouldRunOnlyTheGivenTests()
    {
        var selected = (await DiscoverAsync()).Where(test => test.DisplayName is "Area(1,1)" or "Ignored").ToList();
        var sink = new RecordingSink();

        await new TBackend().RunAsync(new BackendRunRequest(_module, TestOptions.Default, selected, ApplyFilters: false), sink, default);

        Assert.That(sink.Results.Values.Select(details => details.Test.Key), Is.EquivalentTo(selected.Select(test => test.Key)));
    }

    [Test]
    public async Task RunAsync_ShouldApplyTheFilterOfTheUser()
    {
        var sink = new RecordingSink();

        await RunAsync(sink, TestOptions.Default with { FilterArguments = ["--filter", "Name=Ignored"], OriginalArguments = ["--filter", "Name=Ignored"] });

        Assert.That(sink.Results.Keys, Is.EqualTo(new[] { "Ignored" }));
    }

    [Test]
    public void RunAsync_ShouldExplain_WhenAnArgumentIsUnknown()
    {
        Assert.That(
            () => RunAsync(new RecordingSink(), TestOptions.Default with { OriginalArguments = ["--unknown-option"] }),
            Throws.TypeOf<TestProcessException>().With.Message.Contains("unknown-option"));
    }

    [Test]
    public void RunAsync_ShouldEndEveryProcess_WhenStopped()
    {
        using var stop = new CancellationTokenSource();
        var sink = new RecordingSink
        {
            OnTest = details =>
            {
                if (details is { Test.DisplayName: "Slow", Status: TestStatus.Running })
                {
                    stop.CancelAfter(1);
                }
            },
        };

        Assert.That(
            () => new TBackend().RunAsync(new BackendRunRequest(_module, TestOptions.Default, null, ApplyFilters: false), sink, new RunCancellation(stop.Token, stop.Token)).WaitAsync(TimeSpan.FromSeconds(20)),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(sink.Results["Slow"].Status, Is.EqualTo(TestStatus.Running));
    }

    private async Task<List<TestDescriptor>> DiscoverAsync()
    {
        var sink = new RecordingSink();
        await new TBackend().DiscoverAsync(_module, TestOptions.Default, sink, CancellationToken.None);

        return [.. sink.Tests.Select(details => details.Test)];
    }

    private Task RunAsync(RecordingSink sink, TestOptions? options = null)
    {
        options ??= TestOptions.Default;

        return new TBackend().RunAsync(new BackendRunRequest(_module, options, Tests: null, options.HasFilter), sink, default);
    }
}

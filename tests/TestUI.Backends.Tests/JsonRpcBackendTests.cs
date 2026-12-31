using TestUI.Backends.JsonRpc;
using TestUI.Contracts;
using TestUI.Engine;

namespace TestUI.Backends.Tests;

[Category("Integration")]
[TestFixture(TestOf = typeof(JsonRpcBackend))]
internal sealed class JsonRpcBackendTests
{
    private static readonly string[] _samples = ["MSTestSample", "NUnitSample", "TUnitSample", "XunitSample"];

    [TestCaseSource(nameof(_samples))]
    public async Task DiscoverAsync_ShouldDescribeEveryTest(string sample)
    {
        var testModule = await Samples.FindAsync(sample);
        var sink = new RecordingSink();

        await new JsonRpcBackend().DiscoverAsync(testModule, TestOptions.Default, sink, CancellationToken.None);

        var tests = sink.Tests.Select(details => details.Test).ToList();
        Assert.That(tests.Select(test => test.MethodName), Is.EquivalentTo(new[] { "Area", "Area", "Slow", "Ignored" }));
        Assert.That(tests.Select(test => test.Namespace), Is.All.EqualTo("Samples.Shapes"));
        Assert.That(tests.Select(test => test.ClassName), Is.All.EqualTo("CircleTests"));
        Assert.That(tests.Select(test => string.Join(',', test.Categories)), Is.All.EqualTo("Fast"));
        Assert.That(tests.Select(test => test.DisplayName), Has.None.Contains("CircleTests"));
        Assert.That(tests.Select(test => Path.GetFileName(test.Location?.File)), Is.All.EqualTo("CircleTests.cs"));
    }

    [TestCaseSource(nameof(_samples))]
    public async Task RunAsync_ShouldReportProgressAndResults(string sample)
    {
        var testModule = await Samples.FindAsync(sample);
        var sink = new RecordingSink();

        await RunAsync(testModule, sink);

        var results = sink.Results.Values.ToList();
        var slow = results.Single(details => details.Test.MethodName == "Slow");
        var failed = results.Single(details => details.Status is TestStatus.Failed);
        Assert.That(results.Select(details => details.Status), Is.EquivalentTo(new[] { TestStatus.Passed, TestStatus.Passed, TestStatus.Failed, TestStatus.Skipped }));
        Assert.That(sink.Tests.Select(details => (details.Test.MethodName, details.Status)), Does.Contain(("Slow", TestStatus.Running)));
        Assert.That(slow.StandardOutput, Does.Contain("Output of a slow test"));
        Assert.That(slow.Duration, Is.GreaterThan(TimeSpan.FromMilliseconds(900)));
        Assert.That(failed.Message, Is.Not.Empty);
        Assert.That(failed.StackTrace, Does.Contain("CircleTests.cs"));
        Assert.That(sink.Processes.Single().ProcessId, Is.Positive);
    }

    [TestCaseSource(nameof(_samples))]
    public async Task RunAsync_ShouldRunOnlyTheGivenTests(string sample)
    {
        var testModule = await Samples.FindAsync(sample);
        var discovery = new RecordingSink();
        await new JsonRpcBackend().DiscoverAsync(testModule, TestOptions.Default, discovery, CancellationToken.None);
        var ignored = discovery.Tests.Select(details => details.Test).Single(test => test.MethodName == "Ignored");
        var sink = new RecordingSink();

        await new JsonRpcBackend().RunAsync(new BackendRunRequest(testModule, TestOptions.Default, [ignored], ApplyFilters: false), sink, default);

        Assert.That(sink.Results.Values.Select(details => details.Test.Key), Is.EqualTo(new[] { ignored.Key }));
    }

    [TestCase("NUnitSample", "--filter", "Name=Ignored")]
    [TestCase("MSTestSample", "--filter", "Name=Ignored")]
    [TestCase("XunitSample", "--filter-method", "*Ignored")]
    public async Task RunAsync_ShouldApplyFilterArguments(string sample, params string[] filter)
    {
        var sink = new RecordingSink();

        await RunAsync(await Samples.FindAsync(sample), sink, TestOptions.Default with { FilterArguments = filter });

        Assert.That(sink.Results.Keys, Is.EqualTo(new[] { "Ignored" }));
    }

    [Test]
    public async Task RunAsync_ShouldApplyTheTreeFilter()
    {
        var sink = new RecordingSink();

        await RunAsync(await Samples.FindAsync("TUnitSample"), sink, TestOptions.Default with { TreeFilter = "/*/*/*/Ignored" });

        Assert.That(sink.Results.Keys, Is.EqualTo(new[] { "Ignored" }));
    }

    [Test]
    public async Task RunAsync_ShouldReportFiles_WhenAControllerProcessConnectsFirst()
    {
        var sink = new RecordingSink();

        await RunAsync(await Samples.FindAsync("MSTestSample"), sink, TestOptions.Default with { ApplicationArguments = ["--report-trx"] });

        Assert.That(sink.Files.Select(file => Path.GetExtension(file.Path)), Does.Contain(".trx"));
        Assert.That(sink.Results, Has.Count.EqualTo(4));
    }

    [Test]
    public async Task RunAsync_ShouldExplain_WhenTheApplicationRejectsAnArgument()
    {
        var testModule = await Samples.FindAsync("NUnitSample");

        Assert.That(
            () => RunAsync(testModule, new RecordingSink(), TestOptions.Default with { ApplicationArguments = ["--unknown"] }),
            Throws.TypeOf<TestProcessException>().With.Message.Contains("--unknown"));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task RunAsync_ShouldEndTheProcess_WhenStopped(bool kill)
    {
        var testModule = await Samples.FindAsync("NUnitSample");
        using var stopSource = new CancellationTokenSource();
        using var killSource = new CancellationTokenSource();
        var sink = new RecordingSink
        {
            OnTest = details =>
            {
                if (details is { Test.MethodName: "Slow", Status: TestStatus.Running })
                {
                    stopSource.CancelAfter(1);

                    if (kill)
                    {
                        killSource.CancelAfter(1);
                    }
                }
            },
        };
        var request = new BackendRunRequest(testModule, TestOptions.Default, Tests: null, ApplyFilters: false);

        Assert.That(
            () => new JsonRpcBackend().RunAsync(request, sink, new RunCancellation(stopSource.Token, killSource.Token)).WaitAsync(TimeSpan.FromSeconds(20)),
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That(() => System.Diagnostics.Process.GetProcessById(sink.Processes.Single().ProcessId), Throws.ArgumentException);
    }

    private static Task RunAsync(TestModule testModule, RecordingSink sink, TestOptions? options = null)
    {
        options ??= TestOptions.Default;

        return new JsonRpcBackend().RunAsync(new BackendRunRequest(testModule, options, Tests: null, options.HasFilter), sink, default);
    }
}

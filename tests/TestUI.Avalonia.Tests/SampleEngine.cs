using System.Threading.Channels;

using TestUI.Contracts;

namespace TestUI.Desktop.Tests;

/// <summary>An engine that shows a finished run, so that screenshots are always the same.</summary>
internal sealed class SampleEngine : IEngineConnection
{
    private static readonly string[] _modules = ["Shop.Orders.Tests", "Shop.Payments.Tests"];

    private readonly Channel<EngineEvent> _events = Channel.CreateUnbounded<EngineEvent>();

    public ChannelReader<EngineEvent> Events => _events.Reader;

    public static IReadOnlyList<TestDescriptor> Tests { get; } =
    [
        .. from name in _modules
           from className in new[] { "CartTests", "InvoiceTests" }
           from method in new[] { "Add_ShouldKeepTheOrder", "Remove_ShouldUpdateTheTotal", "Total_ShouldIncludeTaxes", "Total_ShouldRoundUp" }
           select new TestDescriptor(new TestKey(new ModuleKey(name), $"{className}.{method}"), method)
           {
               Namespace = name.Replace(".Tests", string.Empty, StringComparison.Ordinal),
               ClassName = className,
               MethodName = method,
               Categories = ["Fast"],
               Location = new SourceLocation($"/src/{className}.cs", 42),
           },
    ];

    public ValueTask SendAsync(EngineCommand command, CancellationToken cancellationToken = default)
    {
        switch (command)
        {
            case OpenSources open:
                var modules = _modules.Select(name =>
                    new ModuleSnapshot(new TestModule(new ModuleKey(name), name, TestPlatform.TestingPlatform, $"{name}.dll", null, "net10.0"), ModuleState.Ready, null));
                Write(new WorkspaceChanged(open.Paths, [.. modules], WorkspaceActivity.Idle));

                foreach (var name in _modules)
                {
                    Write(new TestsDiscovered(new ModuleKey(name), [.. Tests.Where(test => test.Key.Module.Value == name)]));
                }

                break;
            case StartRun start:
                Write(new RunStarted(start.Session, RunId.New()));
                Write(new ModuleRunStarted(start.Session, new ModuleKey(_modules[0]), "JSON-RPC", 1));
                Write(new TestsUpdated(start.Session, [.. Tests.Select((test, index) => new TestUpdate(test.Key, GetStatus(index), GetDuration(index), null))]));
                break;
            case LoadTestDetails load:
                var details = new TestDetails(Tests.First(test => test.Key == load.Test), TestStatus.Failed)
                {
                    Duration = GetDuration(2),
                    Message = "The receipt is wrong.\nAssert.That(cart.PrintReceipt(), Is.EqualTo(expected))",
                    Expected = "Order #42\n2 x Coffee        7.00\n1 x Croissant     3.50\nTaxes             2.10\nTotal            12.60",
                    Actual = "Order #42\n2 x Coffee        7.00\n1 x Croissant     3.50\nTotal            10.50",
                    StandardOutput = "Added 2 items\nComputed the total",
                };
                var location = new SourceLocation("/src/CartTests.cs", 47);
                StackTraceLine[] stackTrace =
                [
                    new("at Shop.Orders.CartTests.Total_ShouldIncludeTaxes() in /src/CartTests.cs:line 47", location),
                    new("at System.RuntimeMethodHandle.InvokeMethod(Object target, Void** arguments, Signature sig, Boolean isConstructor)", null),
                ];
                string[] code =
                [
                    "[Test]",
                    "public void Total_ShouldIncludeTaxes()",
                    "{",
                    "    var cart = CreateCart(coffees: 2, croissants: 1);",
                    "",
                    "    Assert.That(cart.PrintReceipt(), Is.EqualTo(expected));",
                    "}",
                ];
                Write(new TestDetailsLoaded(load.Session, details, stackTrace, new SourceSnippet(location, 42, code)));
                break;
        }

        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        _events.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }

    private static TestStatus GetStatus(int index)
    {
        return index switch
        {
            2 => TestStatus.Failed,
            5 => TestStatus.Skipped,
            > 11 => TestStatus.Pending,
            11 => TestStatus.Running,
            _ => TestStatus.Passed,
        };
    }

    private static TimeSpan? GetDuration(int index)
    {
        return index > 10 ? null : TimeSpan.FromMilliseconds(7 * (index + 1));
    }

    private void Write(EngineEvent engineEvent)
    {
        _events.Writer.TryWrite(engineEvent);
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace TestUI.Contracts.Tests;

[TestFixture(TestOf = typeof(ContractsJsonContext))]
internal sealed class ContractsJsonContextTests
{
    private static readonly TestKey _key = new(new ModuleKey("tests.dll|net10.0"), "Shapes.CircleTests.Area(1,1)");

    [TestCase(typeof(EngineCommand))]
    [TestCase(typeof(EngineEvent))]
    public void JsonDerivedType_ShouldBeDeclared_ForEveryMessage(Type root)
    {
        var declared = root.GetCustomAttributes(typeof(JsonDerivedTypeAttribute), inherit: false)
            .Cast<JsonDerivedTypeAttribute>()
            .Select(attribute => attribute.DerivedType);
        var existing = root.Assembly.GetTypes().Where(type => type.IsSubclassOf(root) && !type.IsAbstract);

        Assert.That(declared, Is.EquivalentTo(existing));
    }

    [Test]
    public void Serialize_ShouldKeepTheSelection_WhenACommandMakesARoundTrip()
    {
        var command = new StartRun(SessionId.New(), new TestSelection([_key.Module], [_key]));

        var json = JsonSerializer.Serialize(command, ContractsJsonContext.Default.EngineCommand);
        var copy = JsonSerializer.Deserialize(json, ContractsJsonContext.Default.EngineCommand) as StartRun;

        Assert.That(copy, Is.Not.Null);
        Assert.That(copy!.Session, Is.EqualTo(command.Session));
        Assert.That(copy.Selection.Modules, Is.EqualTo(command.Selection.Modules));
        Assert.That(copy.Selection.Tests, Is.EqualTo(command.Selection.Tests));
    }

    [Test]
    public void Serialize_ShouldKeepTheDescriptor_WhenAnEventMakesARoundTrip()
    {
        var descriptor = new TestDescriptor(_key, "Area(1,1)")
        {
            Namespace = "Shapes",
            ClassName = "CircleTests",
            MethodName = "Area",
            Categories = ["Fast"],
            Location = new SourceLocation("Tests.cs", 12),
        };
        var update = new TestUpdate(_key, TestStatus.Passed, TimeSpan.FromMilliseconds(4.5), descriptor);

        var json = JsonSerializer.Serialize(new TestsUpdated(SessionId.New(), [update]), ContractsJsonContext.Default.EngineEvent);
        var copy = JsonSerializer.Deserialize(json, ContractsJsonContext.Default.EngineEvent) as TestsUpdated;

        Assert.That(json, Does.Contain("\"status\":\"Passed\""));
        Assert.That(copy, Is.Not.Null);
        Assert.That(copy!.Updates[0].Duration, Is.EqualTo(update.Duration));
        Assert.That(copy.Updates[0].Descriptor!.Categories, Is.EqualTo(descriptor.Categories));
        Assert.That(copy.Updates[0].Descriptor!.Location, Is.EqualTo(descriptor.Location));
    }
}

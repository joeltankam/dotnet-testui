using TestUI.Contracts;
using TestUI.Engine.Sessions;

namespace TestUI.Engine.Tests;

[TestFixture(TestOf = typeof(TrxReader))]
internal sealed class TrxReaderTests
{
    private const string Results = """
        <?xml version="1.0" encoding="utf-8"?>
        <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
          <Results>
            <UnitTestResult testId="a" testName="Area" outcome="Passed" duration="00:00:01.5000000" />
            <UnitTestResult testId="b" testName="Divide" outcome="Failed">
              <Output>
                <StdOut>dividing</StdOut>
                <ErrorInfo><Message>Expected 2</Message><StackTrace>at Divide()</StackTrace></ErrorInfo>
              </Output>
            </UnitTestResult>
            <UnitTestResult testId="c" testName="Rows" outcome="Failed">
              <InnerResults>
                <UnitTestResult executionId="c1" testId="c" testName="Rows(1)" outcome="Passed" />
                <UnitTestResult executionId="c2" testId="c" testName="Rows(2)" outcome="NotExecuted" />
              </InnerResults>
            </UnitTestResult>
          </Results>
          <TestDefinitions>
            <UnitTest id="a" storage="C:\bin\Shapes.Tests.dll">
              <TestCategory><TestCategoryItem TestCategory="Fast" /></TestCategory>
              <TestMethod className="Shapes.Tests.CircleTests, Shapes.Tests" name="Area" />
            </UnitTest>
            <UnitTest id="b" storage="C:\bin\Math.Tests.dll"><TestMethod className="Math.Tests.DivideTests" name="Divide" /></UnitTest>
            <UnitTest id="c" storage="C:\bin\Shapes.Tests.dll"><TestMethod className="Shapes.Tests.RowTests" name="Rows" /></UnitTest>
          </TestDefinitions>
        </TestRun>
        """;

    private string _file = null!;

    [SetUp]
    public async Task CreateFileAsync()
    {
        _file = Path.Combine(Directory.CreateTempSubdirectory("testui-tests-").FullName, "run.trx");
        await File.WriteAllTextAsync(_file, Results);
    }

    [TearDown]
    public void DeleteFile()
    {
        Directory.Delete(Path.GetDirectoryName(_file)!, recursive: true);
    }

    [Test]
    public async Task ReadAsync_ShouldGroupTheResultsByAssembly()
    {
        var modules = await TrxReader.ReadAsync(_file, CancellationToken.None);

        Assert.That(modules.Select(module => module.Module.Name), Is.EqualTo(new[] { "Shapes.Tests", "Math.Tests" }));
        Assert.That(modules[0].Results.Select(result => result.Test.DisplayName), Is.EqualTo(new[] { "Area", "Rows(1)", "Rows(2)" }));
    }

    [Test]
    public async Task ReadAsync_ShouldReadTheTestAndItsResult()
    {
        var modules = await TrxReader.ReadAsync(_file, CancellationToken.None);

        var area = modules[0].Results[0];
        var divide = modules[1].Results.Single();
        Assert.That((area.Test.Namespace, area.Test.ClassName, area.Test.MethodName), Is.EqualTo(("Shapes.Tests", "CircleTests", "Area")));
        Assert.That(area.Test.Categories, Is.EqualTo(new[] { "Fast" }));
        Assert.That((area.Status, area.Duration), Is.EqualTo((TestStatus.Passed, TimeSpan.FromSeconds(1.5))));
        Assert.That((divide.Status, divide.Message, divide.StackTrace, divide.StandardOutput), Is.EqualTo((TestStatus.Failed, "Expected 2", "at Divide()", "dividing")));
    }

    [Test]
    public async Task ReadAsync_ShouldShowEachRow_WhenATestHasSeveral()
    {
        var modules = await TrxReader.ReadAsync(_file, CancellationToken.None);

        var rows = modules[0].Results.Where(result => result.Test.MethodName == "Rows").ToList();
        Assert.That(rows.Select(row => row.Test.Key.Uid), Is.EqualTo(new[] { "c1", "c2" }));
        Assert.That(rows.Select(row => row.Status), Is.EqualTo(new[] { TestStatus.Passed, TestStatus.Skipped }));
    }

    [Test]
    public async Task ReadAsync_ShouldThrow_WhenTheFileIsNotATestResultsFile()
    {
        await File.WriteAllTextAsync(_file, "<Project />");

        Assert.That(() => TrxReader.ReadAsync(_file, CancellationToken.None), Throws.TypeOf<InvalidDataException>());
    }
}

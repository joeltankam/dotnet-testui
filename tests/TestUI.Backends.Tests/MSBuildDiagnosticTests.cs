using TestUI.Backends.Projects;
using TestUI.Contracts;

namespace TestUI.Backends.Tests;

[TestFixture(TestOf = typeof(MSBuildDiagnostic))]
internal sealed class MSBuildDiagnosticTests
{
    private static readonly string _file = Path.Combine(Path.GetTempPath(), "Circle.cs");

    [Test]
    public void GetLocation_ShouldReadTheFileAndLine_OfAnError()
    {
        var location = MSBuildDiagnostic.GetLocation($"{_file}(12,5): error CS1002: ; expected [C:\\Tests.csproj]");

        Assert.That(location, Is.EqualTo(new SourceLocation(_file, 12)));
    }

    [Test]
    public void GetLocation_ShouldReadTheFileAndLine_OfAWarningWithARange()
    {
        var location = MSBuildDiagnostic.GetLocation($"{_file}(3,1,4,2): warning CA1822: Mark members as static");

        Assert.That(location, Is.EqualTo(new SourceLocation(_file, 3)));
    }

    [TestCase("CSC : error CS2001: Source file could not be found")]
    [TestCase("Circle.cs(12,5): error CS1002: ; expected")]
    [TestCase("Build succeeded.")]
    public void GetLocation_ShouldBeNull_WithoutAnAbsoluteFile(string line)
    {
        Assert.That(MSBuildDiagnostic.GetLocation(line), Is.Null);
    }
}

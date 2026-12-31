using TestUI.Contracts;
using TestUI.Engine.Sessions;

namespace TestUI.Engine.Tests;

[TestFixture(TestOf = typeof(AssertionMessage))]
internal sealed class AssertionMessageTests
{
    [TestCase("  Assert.That(area, Is.EqualTo(3))\r\n  Expected: 3\r\n  But was:  2\r\n", "3", "2", TestName = "NUnit")]
    [TestCase("Assert.Equal() Failure: Values differ\nExpected: 3\nActual:   2", "3", "2", TestName = "xUnit")]
    [TestCase("Assert.Equal() Failure: Strings differ\n            \u2193 (pos 1)\nExpected: \"abc\"\nActual:   \"axc\"\n            \u2191 (pos 1)", "\"abc\"", "\"axc\"", TestName = "xUnit strings")]
    [TestCase("Assert.AreEqual failed. Expected:<3>. Actual:<2>. Wrong area", "3", "2", TestName = "MSTest")]
    [TestCase("  Expected: \"a\\r\\nb\"\n  But was:  \"C:\\\\new\"", "\"a\nb\"", "\"C:\\new\"", TestName = "Lines of a text")]
    [TestCase("Expected the area to be 3", null, null, TestName = "Free text")]
    public void AddComparison_ShouldFindTheValues(string message, string? expected, string? actual)
    {
        var details = AssertionMessage.AddComparison(new TestDetails(Describe(), TestStatus.Failed) { Message = message });

        Assert.That((details.Expected, details.Actual), Is.EqualTo((expected, actual)));
    }

    [Test]
    public void AddComparison_ShouldKeepTheReportedValues()
    {
        var details = new TestDetails(Describe(), TestStatus.Failed) { Message = "Expected: 3\nActual: 2", Expected = "three" };

        Assert.That(AssertionMessage.AddComparison(details), Is.SameAs(details));
    }

    private static TestDescriptor Describe()
    {
        return new TestDescriptor(new TestKey(new ModuleKey("Tests"), "1"), "Area");
    }
}

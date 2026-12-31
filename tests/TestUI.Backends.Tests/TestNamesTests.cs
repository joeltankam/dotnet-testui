namespace TestUI.Backends.Tests;

[TestFixture(TestOf = typeof(TestNames))]
internal sealed class TestNamesTests
{
    [TestCase("A.B.C", "A.B", "C")]
    [TestCase("A.B.Outer+Inner", "A.B", "Outer+Inner")]
    [TestCase("C", "", "C")]
    [TestCase("", "", "")]
    [TestCase("A.C(1.5)", "A", "C(1.5)")]
    [TestCase("A.C<System.Int32>", "A", "C<System.Int32>")]
    [TestCase("[parser] reads", "", "[parser] reads")]
    public void SplitType_ShouldSeparateTheNamespace(string typeName, string expectedNamespace, string expectedClass)
    {
        Assert.That(TestNames.SplitType(typeName), Is.EqualTo((expectedNamespace, expectedClass)));
    }

    [TestCase("A.C.Area(a: 1)", "A.C", "Area(a: 1)")]
    [TestCase("Area(1)", "A.C", "Area(1)")]
    [TestCase("A.Class.Area", "A.C", "A.Class.Area")]
    [TestCase("Readable name", "", "Readable name")]
    public void GetShortName_ShouldRemoveOnlyTheClass(string displayName, string typeName, string expected)
    {
        Assert.That(TestNames.GetShortName(displayName, typeName), Is.EqualTo(expected));
    }

    [TestCase("Fast", "", "Fast")]
    [TestCase("Category", "Fast", "Fast")]
    [TestCase("Owner", "Ann", "Owner=Ann")]
    public void GetCategory_ShouldNormalizeTraits(string name, string value, string expected)
    {
        Assert.That(TestNames.GetCategory(name, value), Is.EqualTo(expected));
    }
}

using NUnit.Framework;

namespace Samples.Shapes;

[Category("Fast")]
public class CircleTests
{
    [TestCase(1, 1)]
    [TestCase(2, 3)]
    public void Area(int actual, int expected)
    {
        Assert.That(actual, Is.EqualTo(expected));
    }

    [Test]
    public async Task Slow()
    {
        TestContext.Out.WriteLine("Output of a slow test");
        await Task.Delay(1000);
    }

    [Test]
    [Ignore("Not ready")]
    public void Ignored()
    {
    }
}
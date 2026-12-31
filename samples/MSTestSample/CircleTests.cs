using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: DoNotParallelize]

namespace Samples.Shapes;

[TestClass]
[TestCategory("Fast")]
public class CircleTests(TestContext context)
{
    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 3)]
    public void Area(int actual, int expected)
    {
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public async Task Slow()
    {
        context.WriteLine("Output of a slow test");
        await Task.Delay(1000);
    }

    [TestMethod]
    [Ignore("Not ready")]
    public void Ignored()
    {
    }
}
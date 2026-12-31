namespace Samples.Shapes;

[Category("Fast")]
public class CircleTests
{
    [Test]
    [Arguments(1, 1)]
    [Arguments(2, 3)]
    public async Task Area(int actual, int expected)
    {
        await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    public async Task Slow()
    {
        Console.WriteLine("Output of a slow test");
        await Task.Delay(1000);
    }

    [Test]
    [Skip("Not ready")]
    public void Ignored()
    {
    }
}
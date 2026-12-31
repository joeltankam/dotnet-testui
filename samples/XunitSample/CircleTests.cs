using Xunit;

namespace Samples.Shapes;

[Trait("Category", "Fast")]
public class CircleTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 3)]
    public void Area(int actual, int expected)
    {
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task Slow()
    {
        output.WriteLine("Output of a slow test");
        await Task.Delay(1000, TestContext.Current.CancellationToken);
    }

    [Fact(Skip = "Not ready")]
    public void Ignored()
    {
    }
}
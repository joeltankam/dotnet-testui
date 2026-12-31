using Moq;

namespace Component.Core.Tests;

[TestFixture(TestOf = typeof(GreetingService))]
internal sealed class GreetingServiceTests
{
    [TestCase(0, "Good morning, Ada!")]
    [TestCase(11, "Good morning, Ada!")]
    [TestCase(12, "Hello, Ada!")]
    public void Greet_ShouldMatchSalutationToHour_WhenNameIsGiven(int hour, string expected)
    {
        var timeProviderMock = new Mock<TimeProvider>(MockBehavior.Strict);
        timeProviderMock.Setup(t => t.GetUtcNow()).Returns(new DateTimeOffset(2026, 1, 1, hour, 0, 0, TimeSpan.Zero));
        var service = new GreetingService(timeProviderMock.Object);

        var greeting = service.Greet("Ada");

        Assert.That(greeting, Is.EqualTo(expected));
        timeProviderMock.VerifyAll();
    }

    [TestCase("")]
    [TestCase(" ")]
    public void Greet_ShouldThrow_WhenNameIsBlank(string name)
    {
        var service = new GreetingService(TimeProvider.System);

        Assert.That(() => service.Greet(name), Throws.ArgumentException);
    }
}

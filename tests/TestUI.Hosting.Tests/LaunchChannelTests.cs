namespace TestUI.Hosting.Tests;

[TestFixture(TestOf = typeof(LaunchChannel))]
internal sealed class LaunchChannelTests
{
    private string _repository = string.Empty;

    [SetUp]
    public void CreateRepository()
    {
        _repository = Directory.CreateTempSubdirectory("testui-tests-").FullName;
        Directory.CreateDirectory(Path.Combine(_repository, ".git"));
        Directory.CreateDirectory(Path.Combine(_repository, "src"));
    }

    [TearDown]
    public void DeleteRepository()
    {
        Directory.Delete(_repository, recursive: true);
    }

    [Test]
    public async Task TrySendAsync_ShouldReachTheWindow_WhenItIsInTheSameRepository()
    {
        using var closing = new CancellationTokenSource();
        var received = new List<LaunchRequest>();
        var listener = LaunchChannel.ListenAsync(_repository, Receive, closing.Token);

        var first = await LaunchChannel.TrySendAsync(new LaunchRequest(Path.Combine(_repository, "src"), ["-c", "Release"]), CancellationToken.None);
        var second = await LaunchChannel.TrySendAsync(new LaunchRequest(_repository, []), CancellationToken.None);
        await closing.CancelAsync();
        await listener;

        Assert.That(new[] { first, second }, Is.All.True);
        Assert.That(received.Select(request => string.Join(' ', request.Arguments)), Is.EqualTo(new[] { "-c Release", string.Empty }));

        Task Receive(LaunchRequest request)
        {
            received.Add(request);
            return Task.CompletedTask;
        }
    }

    [Test]
    public async Task TrySendAsync_ShouldReturnFalse_WhenThereIsNoWindow()
    {
        var sent = await LaunchChannel.TrySendAsync(new LaunchRequest(_repository, []), CancellationToken.None);

        Assert.That(sent, Is.False);
    }

    [Test]
    public void GetScope_ShouldReturnTheDirectory_WhenThereIsNoRepository()
    {
        Directory.Delete(Path.Combine(_repository, ".git"));

        Assert.That(LaunchChannel.GetScope(_repository), Is.EqualTo(_repository));
    }
}

using System.Net;

using Microsoft.AspNetCore.Mvc.Testing;

namespace Component.Api.Tests;

[TestFixture]
[Category("Integration")]
internal sealed class GreetingEndpointsTests
{
    private readonly WebApplicationFactory<Program> _factory = new();

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    [TestCase("/greetings/Ada", HttpStatusCode.OK)]
    [TestCase("/greetings/%20", HttpStatusCode.BadRequest)]
    [TestCase("/healthz", HttpStatusCode.OK)]
    public async Task Get_ShouldReturnExpectedStatus_WhenPathIsRequested(string path, HttpStatusCode expected)
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(new Uri(path, UriKind.Relative));

        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }
}

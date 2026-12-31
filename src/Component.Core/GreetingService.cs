namespace Component.Core;

/// <summary>
/// Default <see cref="IGreetingService"/>.
/// </summary>
/// <param name="timeProvider">Source of the current time.</param>
public sealed class GreetingService(TimeProvider timeProvider) : IGreetingService
{
    /// <inheritdoc />
    public string Greet(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var salutation = timeProvider.GetUtcNow().Hour < 12 ? "Good morning" : "Hello";

        return $"{salutation}, {name}!";
    }
}

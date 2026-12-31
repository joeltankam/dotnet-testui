namespace Component.Core;

/// <summary>
/// Builds greetings that depend on the time of day.
/// </summary>
public interface IGreetingService
{
    /// <summary>
    /// Greets <paramref name="name"/> according to the current UTC time.
    /// </summary>
    /// <param name="name">Who to greet.</param>
    /// <returns>The greeting.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is null or blank.</exception>
    string Greet(string name);
}

using Microsoft.VisualStudio.TestPlatform.ObjectModel;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Client;

using TestUI.Shared;

namespace TestUI.TestLogger;

/// <summary>Reports found and finished tests to TestUI. VSTest finds it by the name of its file, which must end with TestLogger.dll.</summary>
[FriendlyName("testui")]
[ExtensionUri("logger://testui")]
public sealed class LiveTestLogger : ITestLoggerWithParameters
{
    /// <inheritdoc />
    public void Initialize(TestLoggerEvents events, Dictionary<string, string?> parameters)
    {
        Initialize(events, string.Empty);
    }

    /// <inheritdoc />
    public void Initialize(TestLoggerEvents events, string testRunDirectory)
    {
        var sender = new LiveEventSender();
        events.DiscoveredTests += (_, discovered) =>
        {
            foreach (var test in discovered.DiscoveredTestCases ?? [])
            {
                sender.Send(LiveEventSender.Describe(LiveEventKind.Discovered, test));
            }
        };
        events.DiscoveryComplete += (_, completed) => Complete(sender, !completed.IsAborted);
        events.TestResult += (_, finished) => sender.Send(Describe(finished.Result));
        events.TestRunComplete += (_, completed) => Complete(sender, !completed.IsAborted && completed.Error is null);
    }

    private static void Complete(LiveEventSender sender, bool isNormal)
    {
        // Without this message, TestUI knows that the test process crashed.
        if (isNormal)
        {
            sender.Send(new LiveEvent { Kind = LiveEventKind.Completed });
        }

        sender.Dispose();
    }

    private static LiveEvent Describe(TestResult result)
    {
        var liveEvent = LiveEventSender.Describe(LiveEventKind.Finished, result.TestCase);
        liveEvent.DisplayName = result.DisplayName ?? liveEvent.DisplayName;
        liveEvent.Outcome = result.Outcome.ToString();
        liveEvent.DurationTicks = result.Duration.Ticks;
        liveEvent.Message = result.ErrorMessage ?? string.Empty;
        liveEvent.StackTrace = result.ErrorStackTrace ?? string.Empty;
        liveEvent.StandardOutput = GetMessages(result, TestResultMessage.StandardOutCategory);
        liveEvent.StandardError = GetMessages(result, TestResultMessage.StandardErrorCategory);

        return liveEvent;
    }

    private static string GetMessages(TestResult result, string category)
    {
        return string.Concat(result.Messages.Where(message => message.Category == category).Select(message => message.Text));
    }
}

using System.Globalization;

using TestUI.Contracts;

namespace TestUI.Presentation;

/// <summary>Formats durations for people.</summary>
internal static class DurationFormat
{
    public static string Format(TimeSpan duration)
    {
        var culture = CultureInfo.CurrentCulture;

        return duration switch
        {
            { TotalMilliseconds: < 1 } => string.Format(culture, Strings.DurationMilliseconds, "< 1"),
            { TotalSeconds: < 1 } => string.Format(culture, Strings.DurationMilliseconds, Math.Round(duration.TotalMilliseconds)),
            { TotalMinutes: < 1 } => string.Format(culture, Strings.DurationSeconds, duration.TotalSeconds.ToString("0.0", culture)),
            _ => duration.ToString(duration.TotalHours < 1 ? @"m\:ss" : @"h\:mm\:ss", culture),
        };
    }
}

/// <summary>Names of the test statuses.</summary>
public static class StatusText
{
    /// <summary>Gets the name to display.</summary>
    public static string Get(TestStatus status)
    {
        return status switch
        {
            TestStatus.Pending => Strings.StatusPending,
            TestStatus.Running => Strings.StatusRunning,
            TestStatus.Passed => Strings.StatusPassed,
            TestStatus.Failed => Strings.StatusFailed,
            TestStatus.Skipped => Strings.StatusSkipped,
            TestStatus.Aborted => Strings.StatusAborted,
            TestStatus.Inconclusive => Strings.StatusInconclusive,
            _ => Strings.StatusNotRun,
        };
    }
}

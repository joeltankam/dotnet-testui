using System.Globalization;

using CommunityToolkit.Mvvm.Input;

using TestUI.Contracts;

namespace TestUI.Presentation;

/// <summary>An entry of the execution log.</summary>
public sealed class LogEntry
{
    internal LogEntry(LogWritten written, Func<SourceLocation, Task> open)
    {
        Time = written.Time;
        Severity = written.Severity;
        Source = written.Source;
        Message = written.Message;

        if (written.Location is { } location)
        {
            File = string.Create(CultureInfo.CurrentCulture, $"{Path.GetFileName(location.File)}:{location.Line}");
            FilePath = string.Create(CultureInfo.CurrentCulture, $"{location.File}:{location.Line}");
            Open = new AsyncRelayCommand(() => open(location));
        }
        else
        {
            File = string.Empty;
            FilePath = string.Empty;
            Open = new RelayCommand(static () => { }, static () => false);
        }
    }

    /// <summary>When it was written.</summary>
    public DateTimeOffset Time { get; }

    /// <summary>Its importance.</summary>
    public LogSeverity Severity { get; }

    /// <summary>The file or module it is about.</summary>
    public string Source { get; }

    /// <summary>The text.</summary>
    public string Message { get; }

    /// <summary>File name and line number it points to, or an empty string.</summary>
    public string File { get; }

    /// <summary>Full path and line number it points to, or an empty string.</summary>
    public string FilePath { get; }

    /// <summary>Whether it points to a source file.</summary>
    public bool HasFile => File.Length > 0;

    /// <summary>Opens the file at the line in the editor.</summary>
    public IRelayCommand Open { get; }
}

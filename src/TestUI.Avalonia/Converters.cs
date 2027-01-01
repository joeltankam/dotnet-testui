using System.Globalization;

using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Media;

using TestUI.Contracts;
using TestUI.Presentation;

namespace TestUI.Desktop;

/// <summary>Value conversions used by the views.</summary>
internal static class Converters
{
    /// <summary>Indents a row by its depth.</summary>
    public static readonly IValueConverter Indent = new FuncValueConverter<int, Thickness>(depth => new Thickness(depth * 16, 0, 0, 0));

    /// <summary>Gets the drawing of an icon.</summary>
    public static readonly IValueConverter Icon = new FuncValueConverter<ActionIcon, Geometry?>(icon => GetDrawing(icon.ToString()));

    /// <summary>Whether an action should use the success color.</summary>
    public static readonly IValueConverter IsRunIcon = new FuncValueConverter<ActionIcon, bool>(icon => icon is ActionIcon.Run or ActionIcon.RunAll);

    /// <summary>Whether an action should use the critical color.</summary>
    public static readonly IValueConverter IsStopIcon = new FuncValueConverter<ActionIcon, bool>(icon => icon is ActionIcon.Stop or ActionIcon.ForceStop);

    /// <summary>Gets the drawing of a log entry.</summary>
    public static readonly IValueConverter SeverityIcon = new FuncValueConverter<LogSeverity, Geometry?>(severity => GetDrawing(severity switch
    {
        LogSeverity.Error => "Failed",
        LogSeverity.Warning => "Aborted",
        _ => "Information",
    }));

    /// <summary>Whether a log entry is an error.</summary>
    public static readonly IValueConverter IsError = new FuncValueConverter<LogSeverity, bool>(severity => severity is LogSeverity.Error);

    /// <summary>Whether a log entry is a warning.</summary>
    public static readonly IValueConverter IsWarning = new FuncValueConverter<LogSeverity, bool>(severity => severity is LogSeverity.Warning);

    /// <summary>Whether a line of a comparison belongs to the expected value.</summary>
    public static readonly IValueConverter IsExpected = new FuncValueConverter<DiffKind, bool>(kind => kind is DiffKind.Expected);

    /// <summary>Whether a line of a comparison belongs to the actual value.</summary>
    public static readonly IValueConverter IsActual = new FuncValueConverter<DiffKind, bool>(kind => kind is DiffKind.Actual);

    /// <summary>Gets the arrow of a group.</summary>
    public static readonly IValueConverter Arrow = new FuncValueConverter<bool, Geometry?>(isExpanded => GetDrawing(isExpanded ? "Expanded" : "Collapsed"));

    /// <summary>Shows the time of a log entry.</summary>
    public static readonly IValueConverter Time = new FuncValueConverter<DateTimeOffset, string>(time => time.ToString("T", CultureInfo.CurrentCulture));

    /// <summary>Turns a shortcut into keys, with the main modifier key of the system.</summary>
    public static KeyGesture? ParseGesture(string? shortcut)
    {
        if (string.IsNullOrEmpty(shortcut))
        {
            return null;
        }

        return KeyGesture.Parse(OperatingSystem.IsMacOS() ? shortcut.Replace("Ctrl", "Cmd", StringComparison.Ordinal) : shortcut);
    }

    private static Geometry? GetDrawing(string name)
    {
        return Application.Current!.TryGetResource($"Icon{name}", null, out var geometry) ? geometry as Geometry : null;
    }
}

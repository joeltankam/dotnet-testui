using System.Globalization;

using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Media;

using TestUI.Presentation;

namespace TestUI.Desktop;

/// <summary>Value conversions used by the views.</summary>
internal static class Converters
{
    /// <summary>Indents a row by its depth.</summary>
    public static readonly IValueConverter Indent = new FuncValueConverter<int, Thickness>(depth => new Thickness(depth * 16, 0, 0, 0));

    /// <summary>Gets the drawing of an icon.</summary>
    public static readonly IValueConverter Icon = new FuncValueConverter<ActionIcon, Geometry?>(icon =>
        Application.Current!.TryGetResource($"Icon{icon}", null, out var geometry) ? geometry as Geometry : null);

    /// <summary>Gets the arrow of a group.</summary>
    public static readonly IValueConverter Arrow = new FuncValueConverter<bool, Geometry?>(isExpanded =>
        Application.Current!.TryGetResource(isExpanded ? "IconExpanded" : "IconCollapsed", null, out var geometry) ? geometry as Geometry : null);

    /// <summary>Turns a shortcut into keys, with the main modifier key of the system.</summary>
    public static readonly IValueConverter Gesture = new FuncValueConverter<string?, KeyGesture?>(ParseGesture);

    /// <summary>Shows the time of a log entry.</summary>
    public static readonly IValueConverter Time = new FuncValueConverter<DateTimeOffset, string>(time => time.ToString("T", CultureInfo.CurrentCulture));

    public static KeyGesture? ParseGesture(string? shortcut)
    {
        if (string.IsNullOrEmpty(shortcut))
        {
            return null;
        }

        return KeyGesture.Parse(OperatingSystem.IsMacOS() ? shortcut.Replace("Ctrl", "Cmd", StringComparison.Ordinal) : shortcut);
    }
}

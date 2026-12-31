using System.Globalization;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using TestUI.Presentation;

namespace TestUI.WinUI;

/// <summary>Functions used by the bindings of the views.</summary>
internal static class ViewFunctions
{
    public static Thickness Indent(int depth)
    {
        return new Thickness(depth * 16, 0, 0, 0);
    }

    public static string GetArrow(bool isExpanded)
    {
        return isExpanded ? "\uE70D" : "\uE76C";
    }

    public static string GetGlyph(ActionIcon icon)
    {
        return icon switch
        {
            ActionIcon.Open => "\uE8E5",
            ActionIcon.Build => "\uEC7A",
            ActionIcon.Refresh => "\uE72C",
            ActionIcon.RunAll => "\uEB9D",
            ActionIcon.Run => "\uE768",
            ActionIcon.Repeat => "\uE8EE",
            ActionIcon.Stop => "\uE71A",
            ActionIcon.ForceStop => "\uEA39",
            ActionIcon.Log => "\uE8BC",
            _ => string.Empty,
        };
    }

    public static Visibility Not(bool value)
    {
        return value ? Visibility.Collapsed : Visibility.Visible;
    }

    public static CommandBarDefaultLabelPosition GetLabelPosition(bool showLabels)
    {
        return showLabels ? CommandBarDefaultLabelPosition.Right : CommandBarDefaultLabelPosition.Collapsed;
    }

    public static string FormatTime(DateTimeOffset time)
    {
        return time.ToString("T", CultureInfo.CurrentCulture);
    }
}

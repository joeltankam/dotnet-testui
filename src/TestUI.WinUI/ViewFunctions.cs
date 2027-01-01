using System.Globalization;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using TestUI.Contracts;
using TestUI.Presentation;
using TestUI.Presentation.Tree;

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
            ActionIcon.RunAll => "\uE768",
            ActionIcon.Run => "\uEB9D",
            ActionIcon.RunFailed => "\uE783",
            ActionIcon.RunUntilFailure => "\uE8ED",
            ActionIcon.Repeat => "\uE8EE",
            ActionIcon.Stop => "\uE71A",
            ActionIcon.ForceStop => "\uEA39",
            ActionIcon.Log => "\uE756",
            ActionIcon.Code => "\uE943",
            ActionIcon.Copy => "\uE8C8",
            ActionIcon.Settings => "\uE713",
            ActionIcon.Group => "\uF168",
            ActionIcon.Sort => "\uE8CB",
            _ => string.Empty,
        };
    }

    /// <summary>Selected items are objects, and generated bindings do not convert them.</summary>
    public static object? ToObject(TestNode? node)
    {
        return node;
    }

    public static Visibility Not(bool value)
    {
        return value ? Visibility.Collapsed : Visibility.Visible;
    }

    public static Style? GetActionStyle(ActionIcon icon, bool enabled)
    {
        if (!enabled)
        {
            return null;
        }

        return icon switch
        {
            ActionIcon.Run or ActionIcon.RunAll => (Style)Application.Current.Resources["StatusPassed"],
            ActionIcon.Stop or ActionIcon.ForceStop => (Style)Application.Current.Resources["StatusFailed"],
            _ => null,
        };
    }

    public static Style GetSeverityStyle(LogSeverity severity)
    {
        return (Style)Application.Current.Resources[$"Log{severity}"];
    }

    public static string FormatTime(DateTimeOffset time)
    {
        return time.ToString("T", CultureInfo.CurrentCulture);
    }
}

/// <summary>Chooses how to show a line of a comparison.</summary>
public sealed partial class DiffLineTemplateSelector : DataTemplateSelector
{
    /// <summary>For lines of both values.</summary>
    public DataTemplate? Same { get; set; }

    /// <summary>For lines of the expected value.</summary>
    public DataTemplate? Expected { get; set; }

    /// <summary>For lines of the actual value.</summary>
    public DataTemplate? Actual { get; set; }

    /// <inheritdoc />
    protected override DataTemplate? SelectTemplateCore(object item)
    {
        return ((DiffLine)item).Kind switch
        {
            DiffKind.Expected => Expected,
            DiffKind.Actual => Actual,
            _ => Same,
        };
    }

    /// <inheritdoc />
    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container)
    {
        return SelectTemplateCore(item);
    }
}

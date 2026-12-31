using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

using TestUI.Contracts;

namespace TestUI.WinUI;

/// <summary>Shows a test status with a shape and a color. Public, because the XAML compiler ignores internal controls.</summary>
public sealed partial class StatusIcon : UserControl
{
    /// <summary>Identifies <see cref="Status"/>.</summary>
    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status),
        typeof(TestStatus),
        typeof(StatusIcon),
        new PropertyMetadata(TestStatus.NotRun, (sender, _) => ((StatusIcon)sender).ApplyStyle()));

    /// <summary>Identifies <see cref="Size"/>.</summary>
    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size),
        typeof(double),
        typeof(StatusIcon),
        new PropertyMetadata(14.0, (sender, _) => ((StatusIcon)sender).ApplyStyle()));

    private const string FilledCircle = "\uF136";

    private readonly FontIcon _circle = new() { Glyph = FilledCircle };
    private readonly FontIcon _sign = new();
    private ProgressRing? _ring;

    /// <summary>Creates the control.</summary>
    public StatusIcon()
    {
        IsTabStop = false;
        VerticalAlignment = VerticalAlignment.Center;
        // The row already announces the status.
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Content = new Grid { Children = { _circle, _sign } };
        ApplyStyle();
    }

    /// <summary>Status to show.</summary>
    public TestStatus Status
    {
        get => (TestStatus)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <summary>Width and height.</summary>
    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    private void ApplyStyle()
    {
        var isRunning = Status is TestStatus.Running;
        var hasResult = Status is not (TestStatus.NotRun or TestStatus.Pending or TestStatus.Running);
        ShowRing(isRunning);
        _circle.Visibility = hasResult ? Visibility.Visible : Visibility.Collapsed;
        _sign.Visibility = isRunning ? Visibility.Collapsed : Visibility.Visible;
        _circle.FontSize = _sign.FontSize = Size;
        _sign.Glyph = GetGlyph(Status);

        if (isRunning)
        {
            return;
        }

        // A result is a sign on a filled circle, as in an InfoBar. Without a result, the sign is alone.
        var style = (Style)Application.Current.Resources[$"Status{Status}"];
        _circle.Style = style;
        _sign.Style = hasResult ? (Style)Application.Current.Resources["StatusSign"] : style;
    }

    private void ShowRing(bool isActive)
    {
        // Most icons never need the ring, which is costly.
        if (isActive && _ring is null)
        {
            _ring = new ProgressRing { MinWidth = 0, MinHeight = 0 };
            ((Grid)Content).Children.Add(_ring);
        }

        if (_ring is not null)
        {
            _ring.Width = _ring.Height = Size;
            _ring.IsActive = isActive;
            _ring.Visibility = isActive ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private static string GetGlyph(TestStatus status)
    {
        return status switch
        {
            TestStatus.NotRun => "\uEA3A",
            TestStatus.Pending => "\uE823",
            TestStatus.Passed => "\uF13E",
            TestStatus.Failed => "\uF13D",
            TestStatus.Skipped => "\uF140",
            TestStatus.Aborted => "\uF13C",
            TestStatus.Inconclusive => "\uF142",
            _ => string.Empty,
        };
    }
}

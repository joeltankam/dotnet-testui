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

    private readonly FontIcon _icon = new() { FontSize = 13 };

    /// <summary>Creates the control.</summary>
    public StatusIcon()
    {
        IsTabStop = false;
        VerticalAlignment = VerticalAlignment.Center;
        // The row already announces the status.
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);
        Content = _icon;
        ApplyStyle();
    }

    /// <summary>Status to show.</summary>
    public TestStatus Status
    {
        get => (TestStatus)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    private void ApplyStyle()
    {
        _icon.Style = (Style)Application.Current.Resources[$"Status{Status}"];
    }
}

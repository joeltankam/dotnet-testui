using System.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

using TestUI.Presentation;

namespace TestUI.WinUI;

/// <summary>A toolbar button for a <see cref="UserAction"/>.</summary>
public sealed partial class ActionButton : AppBarButton
{
    /// <summary>Identifies <see cref="Action"/>.</summary>
    public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(
        nameof(Action),
        typeof(UserAction),
        typeof(ActionButton),
        new PropertyMetadata(null, (sender, change) => ((ActionButton)sender).OnActionChanged((UserAction?)change.OldValue, (UserAction?)change.NewValue)));

    /// <summary>Identifies <see cref="ShowLabel"/>.</summary>
    public static readonly DependencyProperty ShowLabelProperty = DependencyProperty.Register(
        nameof(ShowLabel),
        typeof(bool),
        typeof(ActionButton),
        new PropertyMetadata(true, (sender, _) => ((ActionButton)sender).UpdateWidth()));

    /// <summary>Creates a button using the compact toolbar style.</summary>
    public ActionButton()
    {
        Style = (Style)Application.Current.Resources["ToolbarAppBarButton"];
    }

    /// <summary>Whether to show the label next to the icon.</summary>
    public bool ShowLabel
    {
        get => (bool)GetValue(ShowLabelProperty);
        set => SetValue(ShowLabelProperty, value);
    }

    /// <summary>What the button does.</summary>
    public UserAction? Action
    {
        get => (UserAction?)GetValue(ActionProperty);
        set => SetValue(ActionProperty, value);
    }

    private void OnActionChanged(UserAction? before, UserAction? after)
    {
        before?.PropertyChanged -= OnPropertyChanged;
        after?.PropertyChanged += OnPropertyChanged;
        Command = after?.Command;
        Update();
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Update();
    }

    private void UpdateWidth()
    {
        LabelPosition = ViewFunctions.GetLabelPosition(ShowLabel);
        Width = ViewFunctions.GetButtonWidth(ShowLabel);
    }

    private void Update()
    {
        if (Action is { } action)
        {
            Label = action.Label;
            var icon = new FontIcon { Glyph = ViewFunctions.GetGlyph(action.Icon) };
            icon.Style = action.Icon switch
            {
                ActionIcon.Run or ActionIcon.RunAll => (Style)Application.Current.Resources["ToolbarRunIcon"],
                ActionIcon.Stop or ActionIcon.ForceStop => (Style)Application.Current.Resources["ToolbarStopIcon"],
                _ => null,
            };
            Icon = icon;
            ToolTipService.SetToolTip(this, action.ToolTip);
            AutomationProperties.SetName(this, action.Label);
        }
    }
}

/// <summary>A menu item for a <see cref="UserAction"/>.</summary>
public sealed partial class ActionMenuItem : MenuFlyoutItem
{
    /// <summary>Identifies <see cref="Action"/>.</summary>
    public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(
        nameof(Action),
        typeof(UserAction),
        typeof(ActionMenuItem),
        new PropertyMetadata(null, (sender, change) => ((ActionMenuItem)sender).OnActionChanged((UserAction?)change.OldValue, (UserAction?)change.NewValue)));

    /// <summary>What the item does.</summary>
    public UserAction? Action
    {
        get => (UserAction?)GetValue(ActionProperty);
        set => SetValue(ActionProperty, value);
    }

    /// <summary>Whether to show the icon, as context menus do.</summary>
    public bool ShowIcon { get; set; }

    private void OnActionChanged(UserAction? before, UserAction? after)
    {
        before?.PropertyChanged -= OnPropertyChanged;
        after?.PropertyChanged += OnPropertyChanged;
        Command = after?.Command;
        Update();
    }

    private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        Update();
    }

    private void Update()
    {
        if (Action is { } action)
        {
            Text = action.Label;
            KeyboardAcceleratorTextOverride = action.Shortcut;
            Icon = ShowIcon && action.Icon is not ActionIcon.None ? new FontIcon { Glyph = ViewFunctions.GetGlyph(action.Icon) } : null;
        }
    }
}

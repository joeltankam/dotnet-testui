using System.ComponentModel;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

using TestUI.Presentation;

namespace TestUI.WinUI;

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

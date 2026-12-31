using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

using Windows.System;

namespace TestUI.WinUI;

/// <summary>Shares the width between the columns on its two sides, with the pointer or the arrow keys.</summary>
public sealed partial class ColumnSplitter : UserControl
{
    private const double MinColumnWidth = 220;
    private const double KeyboardStep = 24;

    /// <summary>Creates the control.</summary>
    public ColumnSplitter()
    {
        IsTabStop = true;
        ManipulationMode = ManipulationModes.TranslateX;
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        // Without a brush, the pointer goes through.
        Content = new Border { Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent) };
    }

    /// <inheritdoc />
    protected override void OnManipulationDelta(ManipulationDeltaRoutedEventArgs e)
    {
        base.OnManipulationDelta(e);
        Move(e.Delta.Translation.X);
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key is VirtualKey.Left or VirtualKey.Right)
        {
            Move(e.Key is VirtualKey.Left ? -KeyboardStep : KeyboardStep);
            e.Handled = true;
        }
    }

    private void Move(double offset)
    {
        if (Parent is not Grid grid)
        {
            return;
        }

        var left = grid.ColumnDefinitions[Grid.GetColumn(this) - 1];
        var right = grid.ColumnDefinitions[Grid.GetColumn(this) + 1];
        var total = left.ActualWidth + right.ActualWidth;
        var width = Math.Clamp(left.ActualWidth + offset, MinColumnWidth, Math.Max(MinColumnWidth, total - MinColumnWidth));

        // Proportions, so that both columns follow the size of the window.
        left.Width = new GridLength(width, GridUnitType.Star);
        right.Width = new GridLength(Math.Max(0, total - width), GridUnitType.Star);
    }
}

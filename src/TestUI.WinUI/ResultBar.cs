using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;

using TestUI.Presentation;

namespace TestUI.WinUI;

/// <summary>A thin bar that shows the proportions of the results.</summary>
public sealed partial class ResultBar : UserControl
{
    /// <summary>Identifies <see cref="Results"/>.</summary>
    public static readonly DependencyProperty ResultsProperty = DependencyProperty.Register(
        nameof(Results),
        typeof(ResultSummary),
        typeof(ResultBar),
        new PropertyMetadata(default(ResultSummary), (sender, _) => ((ResultBar)sender).Update()));

    private readonly Grid _grid = new() { Height = 4, CornerRadius = new CornerRadius(2), ColumnSpacing = 1 };

    /// <summary>Creates the control.</summary>
    public ResultBar()
    {
        IsTabStop = false;
        // The counters announce the same numbers.
        AutomationProperties.SetAccessibilityView(this, AccessibilityView.Raw);

        foreach (var name in new[] { "ResultPassed", "ResultFailed", "ResultSkipped", "ResultRemaining" })
        {
            var part = new Border { Style = (Style)Application.Current.Resources[name] };
            Grid.SetColumn(part, _grid.ColumnDefinitions.Count);
            _grid.ColumnDefinitions.Add(new ColumnDefinition());
            _grid.Children.Add(part);
        }

        Content = _grid;
        Update();
    }

    /// <summary>Numbers to show.</summary>
    public ResultSummary Results
    {
        get => (ResultSummary)GetValue(ResultsProperty);
        set => SetValue(ResultsProperty, value);
    }

    private void Update()
    {
        var counts = new[] { Results.Passed, Results.Failed, Results.Skipped, Results.Remaining };

        for (var index = 0; index < counts.Length; index++)
        {
            // Without a minimum, one failure among thousands of tests would be invisible.
            _grid.ColumnDefinitions[index].MinWidth = counts[index] > 0 ? 6 : 0;
            _grid.ColumnDefinitions[index].Width = new GridLength(counts[index], GridUnitType.Star);
        }
    }
}

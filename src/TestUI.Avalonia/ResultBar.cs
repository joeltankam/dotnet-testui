using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

using TestUI.Presentation;

namespace TestUI.Desktop;

/// <summary>A thin bar that shows the proportions of the results.</summary>
internal sealed class ResultBar : Control
{
    public static readonly StyledProperty<ResultSummary> ResultsProperty = AvaloniaProperty.Register<ResultBar, ResultSummary>(nameof(Results));

    public static readonly StyledProperty<IBrush?> PassedBrushProperty = AvaloniaProperty.Register<ResultBar, IBrush?>(nameof(PassedBrush));

    public static readonly StyledProperty<IBrush?> FailedBrushProperty = AvaloniaProperty.Register<ResultBar, IBrush?>(nameof(FailedBrush));

    public static readonly StyledProperty<IBrush?> SkippedBrushProperty = AvaloniaProperty.Register<ResultBar, IBrush?>(nameof(SkippedBrush));

    public static readonly StyledProperty<IBrush?> RemainingBrushProperty = AvaloniaProperty.Register<ResultBar, IBrush?>(nameof(RemainingBrush));

    // One failure among thousands of tests must stay visible.
    private const double MinPartWidth = 6;

    static ResultBar()
    {
        AffectsRender<ResultBar>(ResultsProperty, PassedBrushProperty, FailedBrushProperty, SkippedBrushProperty, RemainingBrushProperty);
    }

    public ResultSummary Results
    {
        get => GetValue(ResultsProperty);
        set => SetValue(ResultsProperty, value);
    }

    public IBrush? PassedBrush
    {
        get => GetValue(PassedBrushProperty);
        set => SetValue(PassedBrushProperty, value);
    }

    public IBrush? FailedBrush
    {
        get => GetValue(FailedBrushProperty);
        set => SetValue(FailedBrushProperty, value);
    }

    public IBrush? SkippedBrush
    {
        get => GetValue(SkippedBrushProperty);
        set => SetValue(SkippedBrushProperty, value);
    }

    public IBrush? RemainingBrush
    {
        get => GetValue(RemainingBrushProperty);
        set => SetValue(RemainingBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var parts = new (int Count, IBrush? Brush)[] { (Results.Passed, PassedBrush), (Results.Failed, FailedBrush), (Results.Skipped, SkippedBrush), (Results.Remaining, RemainingBrush) }
            .Where(part => part.Count > 0)
            .ToList();
        var total = parts.Sum(part => part.Count);
        var flexible = Bounds.Width - (parts.Count * MinPartWidth);
        var left = 0.0;

        using (context.PushClip(new RoundedRect(new Rect(Bounds.Size), Bounds.Height / 2)))
        {
            foreach (var (count, brush) in parts)
            {
                var width = MinPartWidth + (flexible * count / total);
                context.FillRectangle(brush ?? Brushes.Transparent, new Rect(left, 0, Math.Max(0, width - 1), Bounds.Height));
                left += width;
            }
        }
    }
}

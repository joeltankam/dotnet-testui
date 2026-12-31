using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace TestUI.Desktop;

/// <summary>An icon drawn with lines, in the color of the text around it.</summary>
internal sealed class LineIcon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty = AvaloniaProperty.Register<LineIcon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<LineIcon>();

    private const double GridSize = 24;
    private const double LineWidth = 1.6;

    static LineIcon()
    {
        AffectsRender<LineIcon>(DataProperty, ForegroundProperty);
    }

    /// <summary>The drawing, on a grid of 24 by 24.</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Data is not { } data)
        {
            return;
        }

        using (context.PushTransform(Matrix.CreateScale(Bounds.Width / GridSize, Bounds.Height / GridSize)))
        {
            context.DrawGeometry(null, new Pen(Foreground, LineWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), data);
        }
    }
}

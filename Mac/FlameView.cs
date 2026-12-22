using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Creaps.Hub;

/// <summary>The Creaps flame, filled from the bottom up to Level (the same drawing as the Windows FlameView).</summary>
public sealed class FlameView : Control
{
    public static readonly StyledProperty<double> LevelProperty = AvaloniaProperty.Register<FlameView, double>(nameof(Level));
    public static readonly StyledProperty<IBrush> FillProperty = AvaloniaProperty.Register<FlameView, IBrush>(nameof(Fill), Brushes.White);
    public static readonly StyledProperty<IBrush> EmptyBrushProperty = AvaloniaProperty.Register<FlameView, IBrush>(nameof(EmptyBrush), Brushes.Transparent);
    public double Level { get => GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public IBrush Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public IBrush EmptyBrush { get => GetValue(EmptyBrushProperty); set => SetValue(EmptyBrushProperty, value); }

    static FlameView() => AffectsRender<FlameView>(LevelProperty, FillProperty, EmptyBrushProperty);

    protected override Size MeasureOverride(Size available)
    {
        var b = Brand.Flame.Bounds;
        double s = Math.Min(double.IsInfinity(available.Width) ? 1 : available.Width / b.Width, double.IsInfinity(available.Height) ? 1 : available.Height / b.Height);
        return new Size(b.Width * s, b.Height * s);
    }

    public override void Render(DrawingContext dc)
    {
        var b = Brand.Flame.Bounds;
        double s = Math.Min(Bounds.Width / b.Width, Bounds.Height / b.Height);
        if (s <= 0) return;
        using (dc.PushTransform(Matrix.CreateTranslation(-b.X - b.Width / 2, -b.Y - b.Height / 2) * Matrix.CreateScale(s, s) * Matrix.CreateTranslation(Bounds.Width / 2, Bounds.Height / 2)))
        {
            dc.DrawGeometry(EmptyBrush, null, Brand.Flame);
            double level = Math.Clamp(Level, 0, 1);
            if (level <= 0.0005) return;
            // the flame itself is always drawn whole and only uncovered from below, so the outline and the colours don't move
            using (dc.PushClip(new Rect(b.X - 1, b.Bottom - level * b.Height, b.Width + 2, level * b.Height + 1)))
                dc.DrawGeometry(Fill, null, Brand.Flame);
        }
    }
}

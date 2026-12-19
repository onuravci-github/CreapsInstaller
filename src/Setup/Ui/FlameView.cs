using System;
using System.Windows;
using System.Windows.Media;

namespace Creaps.Setup.Ui
{
    /// <summary>The Creaps flame, filled from the bottom up to <see cref="Level"/>.</summary>
    public sealed class FlameView : FrameworkElement
    {
        public static readonly DependencyProperty LevelProperty = Reg("Level", 0.0);
        public static readonly DependencyProperty FillProperty = Reg<Brush>("Fill", Brushes.White);
        public static readonly DependencyProperty EmptyBrushProperty = Reg<Brush>("EmptyBrush", new SolidColorBrush(Color.FromArgb(0x14, 255, 255, 255)));
        public static readonly DependencyProperty OutlineBrushProperty = Reg<Brush>("OutlineBrush", null);
        public static readonly DependencyProperty OutlineThicknessProperty = Reg("OutlineThickness", 1.0);

        static DependencyProperty Reg<T>(string name, T def) =>
            DependencyProperty.Register(name, typeof(T), typeof(FlameView), new FrameworkPropertyMetadata(def, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
        /// <summary>Fill of the full part. A gradient is spread over the whole flame, so its colors don't move as the level rises.</summary>
        public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
        public Brush EmptyBrush { get => (Brush)GetValue(EmptyBrushProperty); set => SetValue(EmptyBrushProperty, value); }
        public Brush OutlineBrush { get => (Brush)GetValue(OutlineBrushProperty); set => SetValue(OutlineBrushProperty, value); }
        public double OutlineThickness { get => (double)GetValue(OutlineThicknessProperty); set => SetValue(OutlineThicknessProperty, value); }

        Geometry shape; Size shapeFor;

        protected override Size MeasureOverride(Size available)
        {
            var b = Brand.Flame.Bounds;
            double w = double.IsInfinity(available.Width) ? b.Width : available.Width;
            double h = double.IsInfinity(available.Height) ? b.Height : available.Height;
            double s = Math.Min(w / b.Width, h / b.Height);
            return new Size(b.Width * s, b.Height * s);
        }

        Geometry Shape(Size size)
        {
            if (shape != null && shapeFor == size) return shape;
            var b = Brand.Flame.Bounds;
            double s = Math.Min(size.Width / b.Width, size.Height / b.Height);
            double ox = (size.Width - b.Width * s) / 2 - b.X * s, oy = (size.Height - b.Height * s) / 2 - b.Y * s;
            var g = Brand.Flame.Clone();
            g.Transform = new MatrixTransform(s, 0, 0, s, ox, oy);
            g.Freeze();
            shape = g; shapeFor = size;
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            var size = RenderSize;
            if (size.Width <= 0 || size.Height <= 0) return;
            var g = Shape(size);
            var b = g.Bounds;
            Pen pen = OutlineBrush != null ? new Pen(OutlineBrush, OutlineThickness) : null;
            dc.DrawGeometry(EmptyBrush, null, g);

            double level = Math.Max(0, Math.Min(1, Level));
            if (level > 0.0005)
            {
                Brush fill = Fill;
                if (fill is LinearGradientBrush lg && lg.MappingMode == BrushMappingMode.RelativeToBoundingBox)
                {
                    Func<Point, Point> map = p => new Point(b.Left + p.X * b.Width, b.Top + p.Y * b.Height);
                    var abs = new LinearGradientBrush(lg.GradientStops, map(lg.StartPoint), map(lg.EndPoint)) { MappingMode = BrushMappingMode.Absolute };
                    abs.Freeze();
                    fill = abs;
                }
                // Flat surface: the logo's outline is never distorted, it just fills up.
                double y = b.Bottom - level * b.Height;
                dc.PushClip(g);
                dc.DrawRectangle(fill, null, new Rect(b.Left - 1, y, b.Width + 2, b.Bottom - y + 1));
                dc.Pop();
            }
            if (pen != null) dc.DrawGeometry(null, pen, g);
        }
    }
}

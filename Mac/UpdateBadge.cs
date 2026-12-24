using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Creaps.Hub;

/// <summary>The pictures for the menu bar when updates wait: the flame with room beside it, and the red badge with the number.</summary>
public static class UpdateBadge
{
    /// <summary>Points. The badge sits at the upper right of the flame, both inside one picture of this size.</summary>
    public const double Width = 27, Height = 18, Badge = 13;

    /// <summary>The same red as on Windows.</summary>
    public static readonly IBrush Red = new SolidColorBrush(Color.Parse("#E82F3A")).ToImmutable();

    /// <summary>The flame at the left, black on nothing: macOS colours it to fit the menu bar.</summary>
    public static byte[] Flame()
    {
        using var s = AssetLoader.Open(new Uri("avares://CreapsHub/Assets/menubar.png")); using var flame = new Bitmap(s);
        return Png(Width, Height, dc => dc.DrawImage(flame, new Rect(flame.Size), new Rect(0, 0, 18, 18)));
    }

    /// <summary>A red disc (a little wider for "9+") with the number.</summary>
    public static byte[] Number(int count) => Png(Badge, Badge, dc =>
    {
        var text = HubModel.BadgeNumber(count);
        dc.DrawEllipse(Red, null, new Rect(0, 0, Badge, Badge));
        var t = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("fonts:Inter#Inter", weight: FontWeight.Bold), text.Length > 1 ? 7.5 : 9.5, Brushes.White);
        var shape = t.BuildGeometry(default);
        if (shape == null) return;
        using (dc.PushTransform(Matrix.CreateTranslation(Badge / 2 - shape.Bounds.Center.X, Badge / 2 - shape.Bounds.Center.Y))) dc.DrawGeometry(Brushes.White, null, shape);
    });

    /// <summary>Four pixels for a point: sharp on every screen.</summary>
    static byte[] Png(double w, double h, Action<DrawingContext> draw)
    {
        using var b = new RenderTargetBitmap(new PixelSize((int)(w * 4), (int)(h * 4)), new Vector(384, 384));
        using (var dc = b.CreateDrawingContext()) draw(dc);
        using var m = new MemoryStream();
#pragma warning disable CS0618
        b.Save(m);
#pragma warning restore CS0618
        return m.ToArray();
    }
}

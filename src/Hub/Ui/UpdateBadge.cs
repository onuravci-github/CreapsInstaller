using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Media;
using WF = System.Windows.Forms;
using W = System.Windows;

namespace Creaps.Hub
{
    /// <summary>The red round badge with the number of waiting updates: on the taskbar button and on the tray icon.</summary>
    public static class UpdateBadge
    {
        /// <summary>For the taskbar button (Windows draws it over the lower right corner). Null: no badge.</summary>
        public static ImageSource Taskbar(int count)
        {
            string text = HubModel.BadgeNumber(count);
            if (text.Length == 0) return null;
            var red = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE8, 0x2F, 0x3A));
            var g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(System.Windows.Media.Brushes.Transparent, null, new RectangleGeometry(new W.Rect(0, 0, 16, 16))));
            g.Children.Add(new GeometryDrawing(red, null, new EllipseGeometry(new W.Point(8, 8), 8, 8)));
            var t = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, W.FlowDirection.LeftToRight,
                new Typeface(new System.Windows.Media.FontFamily("Segoe UI"), W.FontStyles.Normal, W.FontWeights.Bold, W.FontStretches.Normal), text.Length > 1 ? 9.5 : 12.5, System.Windows.Media.Brushes.White, 1.0);
            var shape = t.BuildGeometry(new W.Point(0, 0));
            shape.Transform = new TranslateTransform(8 - shape.Bounds.X - shape.Bounds.Width / 2, 8 - shape.Bounds.Y - shape.Bounds.Height / 2);
            g.Children.Add(new GeometryDrawing(System.Windows.Media.Brushes.White, null, shape));
            var i = new DrawingImage(g);
            i.Freeze();
            return i;
        }

        /// <summary>The Hub's icon in the size of the tray, with the badge when something waits. Dispose it after use.</summary>
        public static Icon Tray(int count) => Tray(count, WF.SystemInformation.SmallIconSize.Width);

        public static Icon Tray(int count, int size)
        {
            using (var bmp = TrayPicture(count, size))
            {
                IntPtr h = bmp.GetHicon();
                try { using (var i = Icon.FromHandle(h)) return (Icon)i.Clone(); }   // a copy of its own: the handle belongs to us
                finally { DestroyIcon(h); }
            }
        }

        /// <summary>Without a badge the Hub's own icon. With one the flame moves to the upper left, so the number doesn't cover it.</summary>
        public static Bitmap TrayPicture(int count, int size)
        {
            string text = HubModel.BadgeNumber(count);
            if (text.Length == 0)
                using (var s = W.Application.GetResourceStream(new Uri("pack://application:,,,/CreapsHub;component/creaps.ico")).Stream)
                using (var icon = new Icon(s, size, size))
                using (var own = icon.ToBitmap()) return new Bitmap(own, size, size);
            double d = Math.Round(size * 0.66), gap = Math.Max(1, size / 20.0), k = size;
            var tile = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new W.Rect(0, 0, k, k), k * 0.2, k * 0.2), new EllipseGeometry(new W.Point(k - d / 2, k - d / 2), d / 2 + gap, d / 2 + gap));
            var flame = Brand.Flame.Clone();
            double f = k * 0.74 / flame.Bounds.Height;
            flame.Transform = new MatrixTransform(f, 0, 0, f, k * 0.07 - flame.Bounds.X * f, k * 0.05 - flame.Bounds.Y * f);
            var v = new DrawingVisual();
            using (var dc = v.RenderOpen())
            {
                dc.DrawGeometry(new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x11, 0x11, 0x13)), null, tile);
                dc.PushClip(tile); dc.DrawGeometry(System.Windows.Media.Brushes.White, null, flame); dc.Pop();
                dc.DrawImage(Taskbar(count), new W.Rect(k - d, k - d, d, d));
            }
            var picture = new System.Windows.Media.Imaging.RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            picture.Render(v);
            var px = new byte[size * size * 4];
            new System.Windows.Media.Imaging.FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(px, size * 4, 0);
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var bits = bmp.LockBits(new Rectangle(0, 0, size, size), System.Drawing.Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat);
            Marshal.Copy(px, 0, bits.Scan0, px.Length);
            bmp.UnlockBits(bits);
            return bmp;
        }

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    }
}

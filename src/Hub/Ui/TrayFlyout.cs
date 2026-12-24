using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Creaps.Hub
{
    /// <summary>
    /// Left click on the Hub's tray icon: a small panel above the notification area with the installed apps as square
    /// tiles (icon + name). A click opens the app. The header opens the Hub; when updates wait, a line offers them.
    /// Closes on click-away, Esc or after opening something.
    /// </summary>
    public sealed class TrayFlyout : Window
    {
        const int Cols = 4;
        const double Tile = 84;
        readonly HubModel model;
        readonly Action openHub;
        bool closing;

        public static TrayFlyout Current;
        /// <summary>Clicking the tray icon while the panel is open first deactivates (closes) it: don't reopen at once.</summary>
        static DateTime lastClosed;

        /// <summary>Shows the panel near the tray (or toggles it off when it is already open).</summary>
        public static void Toggle(HubModel model, Action openHub)
        {
            if (Current != null) { Current.CloseNow(); return; }
            if ((DateTime.UtcNow - lastClosed).TotalMilliseconds < 350) return;
            if (!model.IsBusy) model.RefreshInstalled();   // an app may have updated itself since the last look
            Current = new TrayFlyout(model, openHub);
            Current.ShowNearTray();
        }

        public TrayFlyout(HubModel model, Action openHub)
        {
            this.model = model; this.openHub = openHub;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight;
            Title = "Creaps Hub";
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            SetResourceReference(FontFamilyProperty, "UiFont");
            Content = Build();
            Deactivated += (s, e) => CloseNow();
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) CloseNow(); };
            Closed += (s, e) => { if (Current == this) Current = null; };
        }

        static Brush R(string key) => (Brush)Application.Current.FindResource(key);
        static SolidColorBrush C(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

        /// <summary>The panel itself (also rendered on its own by the screenshot mode).</summary>
        public FrameworkElement Panel { get; private set; }

        FrameworkElement Build()
        {
            var apps = model.InstalledApps;
            var stack = new StackPanel();

            // Header: flame + Creaps Hub   ·   "Open Hub" on the right
            var head = new Grid { Margin = new Thickness(4, 0, 0, 10) };
            head.ColumnDefinitions.Add(new ColumnDefinition());
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Path { Data = Brand.Flame, Fill = R("Text1"), Stretch = Stretch.Uniform, Height = 17, VerticalAlignment = VerticalAlignment.Center });
            brand.Children.Add(new TextBlock { Text = "Creaps Hub", FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = R("Text1"), Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
            if (model.HasHubUpdate) { var dot = Dot(new Thickness(6, 1, 0, 0)); dot.VerticalAlignment = VerticalAlignment.Center; brand.Children.Add(dot); }
            head.Children.Add(brand);
            var openLink = Link("\uE8A7", L.Get("flyout.openHub"), () => { CloseNow(); openHub(); });
            Grid.SetColumn(openLink, 1);
            head.Children.Add(openLink);
            stack.Children.Add(head);

            if (apps.Count == 0)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = L.Get("flyout.none"), Foreground = R("Text2"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap,
                    Width = Cols * Tile - 8, Margin = new Thickness(4, 10, 4, 14), TextAlignment = TextAlignment.Center,
                });
            }
            else
            {
                var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = Math.Min(Cols, apps.Count), HorizontalAlignment = HorizontalAlignment.Left };
                foreach (var a in apps) grid.Children.Add(TileFor(a));
                stack.Children.Add(grid);
            }

            // Updates waiting: one quiet line at the bottom
            int n = model.UpdateCount;
            if (n > 0)
            {
                stack.Children.Add(new Border { Height = 1, Background = R("Line"), Margin = new Thickness(2, 10, 2, 8) });
                var up = Link("\uE896", model.PanelUpdateText, () =>
                {
                    CloseNow(); openHub();
                    if (model.UpdateAllCommand.CanExecute(null)) model.UpdateAllCommand.Execute(null);
                }, accent: true);
                up.HorizontalAlignment = HorizontalAlignment.Left;
                stack.Children.Add(up);
            }

            var box = new Border
            {
                CornerRadius = new CornerRadius(14), Background = C(0x17, 0x19, 0x1F), BorderBrush = C(0x34, 0x38, 0x44), BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 12, 12, 12), Child = stack,
            };
            var shadow = new Border { CornerRadius = new CornerRadius(14), Background = C(5, 5, 7), Margin = new Thickness(2, 6, 2, -2), Opacity = 0.75, Effect = new BlurEffect { Radius = 22 } };
            var root = new Grid { Margin = new Thickness(16) };
            root.Children.Add(shadow); root.Children.Add(box);
            Panel = root;
            return root;
        }

        /// <summary>A square tile: the app's icon on a soft glow in its colour, the name under it.</summary>
        FrameworkElement TileFor(AppItem a)
        {
            var glow = new Ellipse { Width = 54, Height = 44, Fill = a.GlowBrush, Opacity = 0, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
            var img = new Image { Source = a.Icon, Width = 38, Height = 38, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var name = new TextBlock
            {
                Text = a.Name, FontSize = 11.5, Foreground = C(0xC9, 0xCD, 0xD6), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(2, 0, 2, 8), TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var inner = new Grid();
            inner.Children.Add(glow); inner.Children.Add(img); inner.Children.Add(name);
            // a small dot when this app has an update
            if (a.IsOutdated)
                inner.Children.Add(Dot(new Thickness(0, 4, 14, 0)));
            var tile = new Border
            {
                Width = Tile - 6, Height = Tile - 6, Margin = new Thickness(3), CornerRadius = new CornerRadius(10),
                Background = Brushes.Transparent, Child = inner, Cursor = Cursors.Hand, ToolTip = a.OpenTip,
            };
            tile.MouseEnter += (s, e) => { tile.Background = C(0x23, 0x26, 0x2E); name.Foreground = R("Text1"); glow.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120))); };
            tile.MouseLeave += (s, e) => { tile.Background = Brushes.Transparent; name.Foreground = C(0xC9, 0xCD, 0xD6); glow.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160))); };
            tile.MouseLeftButtonDown += (s, e) => tile.Background = C(0x2A, 0x2E, 0x38);
            tile.MouseLeftButtonUp += (s, e) => { CloseNow(); model.Open(a); };
            return tile;
        }

        /// <summary>The red dot: something is waiting here. The ring in the panel's colour sets it apart from the icon.</summary>
        static Ellipse Dot(Thickness margin) => new Ellipse { Width = 13, Height = 13, Fill = R("BadgeRed"), Stroke = C(0x17, 0x19, 0x1F), StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = margin };

        static FrameworkElement Link(string glyph, string text, Action run, bool accent = false)
        {
            var fg = accent ? C(0x9A, 0x8C, 0xFF) : C(0xB5, 0xBA, 0xC6);
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var g = new TextBlock { Text = glyph, FontSize = 11, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) };
            g.SetResourceReference(TextBlock.FontFamilyProperty, "Glyphs");
            var t = new TextBlock { Text = text, FontSize = 12, Foreground = fg, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) };
            sp.Children.Add(g); sp.Children.Add(t);
            var b = new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(9, 5, 10, 5), Background = Brushes.Transparent, Child = sp, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            b.MouseEnter += (s, e) => { b.Background = C(0x26, 0x29, 0x32); t.Foreground = accent ? fg : C(0xE7, 0xE9, 0xEE); g.Foreground = t.Foreground; };
            b.MouseLeave += (s, e) => { b.Background = Brushes.Transparent; t.Foreground = fg; g.Foreground = fg; };
            b.MouseLeftButtonUp += (s, e) => run();
            return b;
        }

        /// <summary>Bottom-right above the taskbar (or next to it when the taskbar is on another edge), where the tray is.</summary>
        void ShowNearTray()
        {
            Left = -30000; Top = -30000; Opacity = 0;
            Show();
            UpdateLayout();
            var wa = SystemParameters.WorkArea;
            var full = new Rect(0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
            double w = ActualWidth, h = ActualHeight;
            double x = wa.Right - w + 4, y = wa.Bottom - h + 4;   // the panel's shadow margin may overlap the edge a little
            if (wa.Top > full.Top) y = wa.Top - 4;                // taskbar at the top
            if (wa.Left > full.Left) x = wa.Left - 4;             // taskbar on the left
            Left = x; Top = y + (wa.Top > full.Top ? -8 : 8);
            Activate();
            var k = new DoubleAnimation(Top, y, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            BeginAnimation(TopProperty, k);
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(110)));
        }

        public void CloseNow()
        {
            if (closing) return;
            closing = true;
            lastClosed = DateTime.UtcNow;
            if (Current == this) Current = null;
            Close();
        }
    }
}

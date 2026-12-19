using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Creaps.Setup.Engine;

namespace Creaps.Setup.Ui
{
    /// <summary>
    /// Branded error window for problems before the installer window exists (damaged file, bare stub, start-up crash).
    /// Same look as the installer window; replaces every Windows message box.
    /// </summary>
    public sealed class ErrorWindow : Window
    {
        public sealed class Model
        {
            public Brush AccentGradient { get; } = Freeze(new LinearGradientBrush(C("#6E8DFF"), C("#A06BFF"), 35));
            public Brush OnAccentBrush { get; } = Brushes.White;
            public bool ButtonGlow => true;
            public Brush AccentTextBrush { get; } = Freeze(new SolidColorBrush(C("#9AAEFF")));
            static Color C(string h) => (Color)ColorConverter.ConvertFromString(h);
            static Brush Freeze(Brush b) { b.Freeze(); return b; }
        }

        public ErrorWindow(string title, string message, string details)
        {
            Title = "Creaps Setup";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = (FontFamily)Application.Current.FindResource("UiFont");
            UseLayoutRounding = true;
            DataContext = new Model();
            try { Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Ui/creaps.ico")); } catch { }

            var text1 = new SolidColorBrush(Color.FromRgb(0xE7, 0xE9, 0xEE));
            var text2 = new SolidColorBrush(Color.FromRgb(0x95, 0x9B, 0xA8));
            Resources["Text1"] = text1; Resources["Text2"] = text2;
            Resources["HoverFill"] = new SolidColorBrush(Color.FromRgb(0x2F, 0x33, 0x3D));

            var card = new Grid { Width = 420, Background = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1B)) };
            card.Loaded += (s, e) => card.Clip = new RectangleGeometry(new Rect(0, 0, card.ActualWidth, card.ActualHeight), 16, 16);
            var stack = new StackPanel();
            card.Children.Add(stack);

            // Header: logo + wordmark, close button
            var header = new Grid { Height = 52, Background = Brushes.Transparent };
            header.MouseLeftButtonDown += (s, e) => { try { DragMove(); } catch { } };
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new System.Windows.Shapes.Path { Data = Brand.Flame, Fill = text1, Stretch = Stretch.Uniform, Height = 26 });
            brand.Children.Add(new TextBlock { Text = "Creaps", Foreground = text1, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(9, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center });
            header.Children.Add(brand);
            var close = new Button { Content = "\uE8BB", Style = (Style)Application.Current.FindResource("CloseButton"), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 12, 0) };
            close.Click += (s, e) => Close();
            header.Children.Add(close);
            stack.Children.Add(header);

            var body = new StackPanel { Margin = new Thickness(36, 14, 36, 28) };
            var badge = new Grid { Width = 64, Height = 64, HorizontalAlignment = HorizontalAlignment.Center };
            badge.Children.Add(new System.Windows.Shapes.Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0x21, 0x24, 0x2C)) });
            badge.Children.Add(new TextBlock { Text = "\uE7BA", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 26, Foreground = (Brush)Application.Current.FindResource("Warning"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) });
            body.Children.Add(badge);
            body.Children.Add(new TextBlock { Text = title, Foreground = text1, FontSize = 22, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0) });
            body.Children.Add(new TextBlock { Text = message, Foreground = text2, FontSize = 13.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, LineHeight = 20, Margin = new Thickness(0, 6, 0, 0) });

            var ok = new Button { Content = Loc.T("done.close"), Style = (Style)Application.Current.FindResource("PrimaryButton"), Width = 300, Margin = new Thickness(0, 26, 0, 0), IsDefault = true };
            ok.Click += (s, e) => Close();
            body.Children.Add(ok);
            if (!string.IsNullOrEmpty(details))
            {
                var copy = new Button { Content = Loc.T("error.copy"), Style = (Style)Application.Current.FindResource("GhostButton"), Width = 300, Margin = new Thickness(0, 8, 0, 0) };
                copy.Click += (s, e) => { try { Clipboard.SetText(details); copy.Content = Loc.T("error.copied"); } catch { } };
                body.Children.Add(copy);
            }
            stack.Children.Add(body);

            var shadow = new Border { CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x0A, 0x0C)), Margin = new Thickness(1),
                Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 8, Direction = 270, Opacity = 0.55 } };
            var edge = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x1A, 255, 255, 255)), IsHitTestVisible = false };
            var root = new Grid { Margin = new Thickness(28) };
            root.Children.Add(shadow); root.Children.Add(card); root.Children.Add(edge);
            Content = root;
            KeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            Log.Write("ui: start-up error window: " + title + " | " + message);
        }
    }
}

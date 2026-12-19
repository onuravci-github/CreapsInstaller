using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Documents;

namespace Creaps.Hub
{
    /// <summary>The ⋯ menu of an app: What's new, install folder, check for updates, repair, uninstall.</summary>
    public static class AppMenu
    {
        public static void Show(HubModel hub, AppItem app, FrameworkElement anchor)
        {
            var list = new StackPanel();
            var popup = new Popup
            {
                PlacementTarget = anchor, Placement = PlacementMode.Bottom, HorizontalOffset = anchor.ActualWidth - 236, VerticalOffset = 6,
                AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade,
            };
            void Add(string glyph, string text, bool danger, Action run)
            {
                var color = danger ? (Brush)Application.Current.FindResource("Error") : (Brush)Application.Current.FindResource("Text1");
                var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("Glyphs"), FontSize = 13, Width = 26, Foreground = danger ? color : (Brush)Application.Current.FindResource("Text2"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 0, 0) });
                sp.Children.Add(new TextBlock { Text = text, FontSize = 13, Foreground = color, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 1) });
                var row = new Border { CornerRadius = new CornerRadius(8), Height = 36, Padding = new Thickness(10, 0, 10, 0), Background = Brushes.Transparent, Child = sp, Cursor = Cursors.Hand };
                row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x33, 0x3D));
                row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (s, e) => { popup.IsOpen = false; run(); };
                list.Children.Add(row);
            }
            Add("\uE789", L.Get("menu.whatsnew"), false, () => hub.ShowWhatsNew(app));
            Add("\uE72C", L.Get("menu.check"), false, () => hub.CheckReleases());
            if (app.Installed != null)
            {
                Add("\uE838", L.Get("menu.folder"), false, () => hub.OpenFolder(app));
                if (app.Release != null && !app.Busy) Add("\uE90F", L.Get("menu.reinstall"), false, () => hub.Install(new[] { app }));
                list.Children.Add(new Border { Height = 1, Background = (Brush)Application.Current.FindResource("Line"), Margin = new Thickness(8, 5, 8, 5) });
                Add("\uE74D", L.Get("menu.uninstall"), true, () => hub.Uninstall(app));
            }
            var shadow = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(10, 10, 12)), Margin = new Thickness(2, 4, 2, 0), Opacity = 0.7, Effect = new BlurEffect { Radius = 20 } };
            var box = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(0x21, 0x24, 0x2C)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x38, 0x44)), BorderThickness = new Thickness(1), Padding = new Thickness(6), Child = list };
            var root = new Grid { Width = 236, Margin = new Thickness(14) };
            root.Children.Add(shadow); root.Children.Add(box);
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            root.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
            popup.HorizontalOffset -= 14; popup.VerticalOffset -= 14;
            popup.Child = root;
            popup.IsOpen = true;
        }
    }
}

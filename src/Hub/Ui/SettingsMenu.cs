using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Microsoft.Win32;

namespace Creaps.Hub
{
    /// <summary>The gear menu in the title bar. For now one setting: start the Hub with Windows (HKCU Run, minimized).</summary>
    public static class SettingsMenu
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "CreapsHub";

        public static bool AutoStart
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k?.GetValue(RunName) is string v && v.IndexOf(Paths.Exe, StringComparison.OrdinalIgnoreCase) >= 0; }
                catch { return false; }
            }
            set
            {
                try
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (value) k.SetValue(RunName, "\"" + Paths.Exe + "\" --minimized");
                        else if (k.GetValue(RunName) != null) k.DeleteValue(RunName);
                    }
                    Log.Write("autostart: " + value);
                }
                catch (Exception x) { Log.Write("autostart: " + x.Message); }
            }
        }

        public static void Show(FrameworkElement anchor)
        {
            var list = new StackPanel();
            var popup = new Popup
            {
                PlacementTarget = anchor, Placement = PlacementMode.Bottom, HorizontalOffset = anchor.ActualWidth - 250, VerticalOffset = -8,
                AllowsTransparency = true, StaysOpen = false, PopupAnimation = PopupAnimation.Fade,
            };
            bool on = AutoStart;
            var check = new TextBlock { Text = on ? "\uE73E" : "", FontFamily = (FontFamily)Application.Current.FindResource("Glyphs"), FontSize = 13, Width = 26, Foreground = (Brush)Application.Current.FindResource("Text1"), VerticalAlignment = VerticalAlignment.Center };
            var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(check);
            sp.Children.Add(new TextBlock { Text = L.Get("autostart"), FontSize = 13, Foreground = (Brush)Application.Current.FindResource("Text1"), VerticalAlignment = VerticalAlignment.Center });
            var row = new Border { CornerRadius = new CornerRadius(8), Height = 36, Padding = new Thickness(10, 0, 10, 0), Background = Brushes.Transparent, Child = sp, Cursor = Cursors.Hand };
            row.MouseEnter += (s, e) => row.Background = new SolidColorBrush(Color.FromRgb(0x2F, 0x33, 0x3D));
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, e) => { AutoStart = !on; on = AutoStart; check.Text = on ? "\uE73E" : ""; };
            list.Children.Add(row);

            var shadow = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(10, 10, 12)), Margin = new Thickness(2, 4, 2, 0), Opacity = 0.7, Effect = new BlurEffect { Radius = 20 } };
            var box = new Border { CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.FromRgb(0x21, 0x24, 0x2C)), BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x38, 0x44)), BorderThickness = new Thickness(1), Padding = new Thickness(6), Child = list };
            var root = new Grid { Width = 250, Margin = new Thickness(14) };
            root.Children.Add(shadow); root.Children.Add(box);
            TextOptions.SetTextFormattingMode(root, TextFormattingMode.Ideal);
            root.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
            popup.Child = root;
            popup.IsOpen = true;
        }
    }
}

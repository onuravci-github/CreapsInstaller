using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Creaps.Hub;

/// <summary>
/// A click on the Hub's menu bar icon: a small panel under it with the installed apps as tiles. A click opens the app.
/// Closes on click-away, Esc or after opening something.
/// </summary>
public sealed class PanelWindow : Window
{
    const int Cols = 4;
    const double Tile = 84, Edge = 16;
    readonly HubModel model;
    bool closing; int front;
    static PanelWindow current;
    static DateTime lastClosed;

    /// <summary>x: middle of the menu bar icon, y: lower edge of the menu bar. A second click closes the panel.</summary>
    public static void Toggle(HubModel model, double x, double y)
    {
        if (current != null) { current.CloseNow(); return; }
        if ((DateTime.UtcNow - lastClosed).TotalMilliseconds < 350) return;   // the click on the icon closed it by taking the focus
        if (!model.IsBusy) model.RefreshInstalled();   // the window may have been closed for days
        current = new PanelWindow(model);
        current.ShowAt(x, y);
    }

    public PanelWindow(HubModel model)
    {
        this.model = model;
        Title = "Creaps Hub"; CanResize = false; ShowInTaskbar = false; Topmost = true; WindowStartupLocation = WindowStartupLocation.Manual;
        WindowDecorations = WindowDecorations.None; Background = Brushes.Transparent; TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        var content = Build();
        Content = content;
        // SizeToContent isn't reliable for borderless windows: measured here
        content.Measure(new Size(Cols * Tile + 26 + 2 * Edge, double.PositiveInfinity));
        Width = Math.Ceiling(content.DesiredSize.Width); Height = Math.Ceiling(content.DesiredSize.Height);
        Deactivated += (_, _) => CloseNow();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { int before = front; CloseNow(); Native.Activate(before); } };
        Closed += (_, _) => { if (current == this) current = null; };
    }

    Control Build()
    {
        var apps = model.InstalledApps;
        var stack = new StackPanel { Width = Cols * Tile };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(6, 0, 0, 8) };
        var brand = Ui.Row(8, new Avalonia.Controls.Shapes.Path { Data = Brand.Flame, Fill = Ui.Res("Text1"), Stretch = Stretch.Uniform, Height = 17, VerticalAlignment = VerticalAlignment.Center }, Ui.Text("Creaps Hub", 13.5, "Text1", FontWeight.SemiBold));
        if (model.HasHubUpdate) brand.Children.Add(Dot(HorizontalAlignment.Left, VerticalAlignment.Center, new Thickness(-3, 1, 0, 0)));
        head.Children.Add(brand);
        var open = Link("\uE8A7", L.Get("flyout.openHub"), App.OpenHub); Grid.SetColumn(open, 1); head.Children.Add(open);
        stack.Children.Add(head);

        if (apps.Count == 0)
        {
            var none = Ui.Text(L.Get("flyout.none"), 13, "Text2", wrap: true);
            none.TextAlignment = TextAlignment.Center; none.Margin = new Thickness(12, 10, 12, 14); stack.Children.Add(none);
        }
        else
        {
            var grid = new UniformGrid { Columns = Cols, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var a in apps) grid.Children.Add(TileFor(a));
            stack.Children.Add(grid);
        }

        stack.Children.Add(new Border { Height = 1, Background = Ui.Res("Line"), Margin = new Thickness(2, 8, 2, 6) });
        var foot = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var left = model.UpdateCount > 0
            ? Link("\uE896", model.PanelUpdateText, () => { App.OpenHub(); if (model.UpdateAllCommand.CanExecute(null)) model.UpdateAllCommand.Execute(null); }, "TintText")
            : Link("\uE72C", L.Get("tray.check"), () => { App.OpenHub(); model.CheckNow(); });
        left.HorizontalAlignment = HorizontalAlignment.Left; foot.Children.Add(left);
        var quit = Link("\uE7E8", L.Get("flyout.quit"), App.Quit); Grid.SetColumn(quit, 1); foot.Children.Add(quit);
        stack.Children.Add(foot);

        return new Border
        {
            Margin = new Thickness(Edge, 6, Edge, Edge + 10), CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(Color.Parse("#17191F")), BorderBrush = Ui.Res("Line2"), BorderThickness = new Thickness(1),
            Padding = new Thickness(12), BoxShadow = BoxShadows.Parse("0 6 18 0 #99000000"), Child = stack,
        };
    }

    /// <summary>The red dot: something is waiting here. The ring in the panel's colour sets it apart from the icon.</summary>
    static Ellipse Dot(HorizontalAlignment h, VerticalAlignment v, Thickness margin) => new() { Width = 13, Height = 13, Fill = UpdateBadge.Red, Stroke = new SolidColorBrush(Color.Parse("#17191F")), StrokeThickness = 2, HorizontalAlignment = h, VerticalAlignment = v, Margin = margin };

    /// <summary>The app's icon and its name; a red dot when it has an update.</summary>
    Button TileFor(AppItem a)
    {
        var img = new Image { Source = a.Icon, Width = 38, Height = 38, HorizontalAlignment = HorizontalAlignment.Center };
        RenderOptions.SetBitmapInterpolationMode(img, BitmapInterpolationMode.HighQuality);
        var name = new TextBlock { Text = a.Name, HorizontalAlignment = HorizontalAlignment.Center };
        var p = new Panel { Width = 78, Children = { Ui.Col(6, img, name) } };
        if (a.IsOutdated) p.Children.Add(Dot(HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, -3, 13, 0)));
        var b = Ui.Button(p, "tile", () => { CloseNow(); if (a.Installed?.NeedsApproval == true) App.OpenHub(); model.Open(a); });
        ToolTip.SetTip(b, a.OpenTip);
        return b;
    }

    Button Link(string glyph, string text, Action run, string color = "Text2")
    {
        var b = Ui.Button(Ui.Row(7, Ui.Icon(glyph, 15, color), Ui.Text(text, 13, color)), "row", () => { CloseNow(); run(); });
        b.Height = 30; return b;
    }

    void ShowAt(double x, double y)
    {
        var at = new PixelPoint((int)(x - Width / 2), (int)y);
        if ((Screens.ScreenFromPoint(new PixelPoint((int)x, (int)y + 2)) ?? Screens.Primary) is { } s)
            at = at.WithX(Math.Clamp(at.X, s.Bounds.X, Math.Max(s.Bounds.X, s.Bounds.X + s.Bounds.Width - (int)Width)));
        front = Native.FrontApp();   // Esc gives the keyboard back to the app the user was in
        Position = at;
        if (TryGetPlatformHandle() is { HandleDescriptor: "NSWindow" } h) Native.OverEverySpace(h.Handle);
        Show(); Activate();
    }

    void CloseNow()
    {
        if (closing) return;
        closing = true; lastClosed = DateTime.UtcNow;
        if (current == this) current = null;
        Close();
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Creaps.Hub;

/// <summary>Small building blocks for the parts written in code.</summary>
public static class Ui
{
    public static IBrush Res(string key) => Application.Current.TryGetResource(key, null, out var v) && v is IBrush b ? b : Brushes.White;
    public static TextBlock Text(string text, double size = 13, string color = null, FontWeight weight = FontWeight.Normal, bool wrap = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap };
        if (color != null) t.Foreground = Res(color);
        return t;
    }
    public static GlyphIcon Icon(string glyph, double size, string color = null) => new() { Glyph = glyph, Size = size, Brush = color == null ? null : Res(color), VerticalAlignment = VerticalAlignment.Center };
    public static StackPanel Row(double spacing, params Control[] c) { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing }; p.Children.AddRange(c); return p; }
    public static StackPanel Col(double spacing, params Control[] c) { var p = new StackPanel { Spacing = spacing }; p.Children.AddRange(c); return p; }
    public static Button Button(object content, string kinds, Action click)
    {
        var b = new Button { Content = content };
        b.Classes.AddRange(kinds.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        b.Click += (_, _) => click();
        return b;
    }
}

/// <summary>Line height for a font size (texts that set their own keep it).</summary>
public sealed class LineRoom : Avalonia.Data.Converters.IValueConverter
{
    public static readonly LineRoom I = new();
    public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c) => v is double size ? Math.Round(size * 1.38) : double.NaN;
    public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
}

/// <summary>Menus and dialogs, drawn over the window's content. One menu and one dialog at a time.</summary>
public sealed class Overlay : Panel
{
    readonly HubModel model;
    readonly Panel menuLayer = new() { IsVisible = false, Background = Brushes.Transparent };
    readonly Panel dialogLayer = new() { IsVisible = false, Background = new SolidColorBrush(Color.Parse("#B30B0C0F")) };
    HubDialog shown;
    IInputElement before;   // had the keyboard before the dialog
    Func<Control> menuContent; Control menuAnchor; double menuWidth;

    public Overlay(HubModel model)
    {
        this.model = model;
        Children.Add(dialogLayer); Children.Add(menuLayer);
        // Tab stays inside: nothing behind a question can be pressed
        KeyboardNavigation.SetTabNavigation(dialogLayer, KeyboardNavigationMode.Cycle); KeyboardNavigation.SetTabNavigation(menuLayer, KeyboardNavigationMode.Cycle);
        menuLayer.PointerPressed += (_, e) => { if (e.Source == menuLayer) { CloseMenu(); e.Handled = true; } };
        model.PropertyChanged += (_, e) => { if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(HubModel.Dialog)) ShowDialog(); };
    }

    public bool IsOpen => menuLayer.IsVisible || dialogLayer.IsVisible;

    /// <summary>Esc: the menu, else the dialog.</summary>
    public bool CloseTop()
    {
        if (menuLayer.IsVisible) { CloseMenu(); return true; }
        if (dialogLayer.IsVisible) { model.Dialog = null; return true; }
        return false;
    }

    /// <summary>
    /// Return in a dialog presses its main button, whatever has the keyboard. Without one (removing an app) it only presses a
    /// button chosen with Tab: never a decision by accident. False: not for the dialog.
    /// </summary>
    public bool Return()
    {
        if (menuLayer.IsVisible || !dialogLayer.IsVisible) return false;
        if (dialogLayer.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsDefault) is { } main) { main.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); return true; }
        return !(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Button b && b is not CheckBox && b.Classes.Contains(":focus-visible"));
    }

    // ---------- menus ----------

    void CloseMenu() { menuLayer.IsVisible = false; menuLayer.Children.Clear(); menuContent = null; }

    void ShowMenu(Control anchor, double width, Func<Control> content)
    {
        menuAnchor = anchor; menuWidth = width; menuContent = content;
        BuildMenu();
    }

    void BuildMenu()
    {
        menuLayer.Children.Clear();
        var box = new Border
        {
            Width = menuWidth, CornerRadius = new CornerRadius(12), Background = Ui.Res("CardHover"), BorderBrush = Ui.Res("Line2"), BorderThickness = new Thickness(1), Padding = new Thickness(6),
            BoxShadow = BoxShadows.Parse("0 8 28 0 #B3000000"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = menuContent(),
        };
        menuLayer.IsVisible = true; menuLayer.Children.Add(box);   // measured with its styles, so in the window
        // under the button, right edges in line; above it when there is no room below
        var at = menuAnchor.TranslatePoint(new Point(menuAnchor.Bounds.Width, menuAnchor.Bounds.Height), this) ?? default;
        box.Measure(new Size(menuWidth, double.PositiveInfinity));
        double y = at.Y + 6, h = box.DesiredSize.Height;
        if (y + h > Bounds.Height - 8) y = Math.Max(8, at.Y - menuAnchor.Bounds.Height - 6 - h);
        box.Margin = new Thickness(Math.Max(8, at.X - menuWidth), y, 0, 0);
    }

    Button MenuRow(string glyph, string text, Action run, bool danger = false, bool keepOpen = false)
    {
        var row = Ui.Row(12, new Panel { Width = 16, Children = { Ui.Icon(glyph, 15, danger ? "Error" : "Text2") } }, Ui.Text(text, 13, danger ? "Error" : "Text1"));
        return Ui.Button(row, "row", () => { if (!keepOpen) CloseMenu(); run(); if (keepOpen && menuContent != null) BuildMenu(); });
    }

    static Border Line() => new() { Height = 1, Background = Ui.Res("Line2"), Margin = new Thickness(8, 5) };

    public void ShowAppMenu(AppItem app, Control anchor) => ShowMenu(anchor, 236, () =>
    {
        var l = Ui.Col(0, MenuRow("\uE789", L.Get("menu.whatsnew"), () => model.ShowWhatsNew(app)), MenuRow("\uE72C", L.Get("menu.check"), model.CheckReleases));
        if (app.Installed == null) return l;
        l.Children.Add(MenuRow("\uE838", L.Get("menu.folder"), () => model.OpenFolder(app)));
        if (app.Installed.NeedsApproval) l.Children.Add(MenuRow("\uEA18", L.Get("menu.allow"), () => model.ShowApproval(app)));
        if (app.Busy) return l;
        if (app.Release != null) l.Children.Add(MenuRow("\uE90F", L.Get("menu.reinstall"), () => model.Install(new[] { app })));
        l.Children.Add(Line());
        l.Children.Add(MenuRow("\uE74D", L.Get("menu.uninstall"), () => model.Uninstall(app), danger: true));
        return l;
    });

    public void ShowSettings(Control anchor) => ShowMenu(anchor, 304, () =>
    {
        string Tick(bool on) => on ? "\uE73E" : "";
        var s = HubSettings.Current;
        var login = MenuRow(Tick(LoginItem.On), L.Get("autostart"), () => LoginItem.Set(!LoginItem.On), keepOpen: true);
        var l = Ui.Col(0, login);
        if (!LoginItem.Possible)
        {
            login.IsEnabled = false;
            var why = Ui.Text(L.Get("settings.place"), 12, "Text3", wrap: true); why.Margin = new Thickness(38, -4, 8, 6); l.Children.Add(why);
        }
        l.Children.Add(MenuRow(Tick(s.KeepInMenuBar), L.Get("trayOnClose"), () => { s.KeepInMenuBar = !s.KeepInMenuBar; s.Save(); App.ShowStatusItem(s.KeepInMenuBar); }, keepOpen: true));
        l.Children.Add(MenuRow("\uE774", L.Get("language"), () => model.LangCommand.Execute(null), keepOpen: true));
        l.Children.Add(Line());
        l.Children.Add(MenuRow("\uEA18", L.Get("settings.why"), ShowWhy));
        l.Children.Add(MenuRow("\uE72C", "Creaps Hub " + HubInfo.Version, () => { model.HubCardOpen = true; if (!model.HasHubUpdate) model.HubCheckCommand.Execute(null); }));
        return l;
    });

    void ShowWhy()
    {
        var d = new HubDialog { Title = L.Get("why.title"), Text = L.Get("why.text"), Steps = new[] { L.Get("why.step1"), L.Get("allow.step2"), L.Get("why.step3") }, Note = L.Get("allow.note") };
        d.Buttons.Add((L.Get("allow.settings"), "", () => { Task.Run(() => Sys.OpenSecuritySettings()); return false; }));
        d.Buttons.Add((L.Get("ok"), "primary", () => true));
        model.Dialog = d;
    }

    // ---------- dialogs ----------

    void ShowDialog()
    {
        if (model.Dialog == shown) return;
        shown = model.Dialog;
        if (!dialogLayer.IsVisible) before = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        dialogLayer.Children.Clear(); dialogLayer.IsVisible = shown != null;
        if (shown is not { } d) { if (before is Control { IsEffectivelyVisible: true } c0) c0.Focus(); before = null; return; }
        var col = Ui.Col(0);
        void Add(Control c, double top) { c.Margin = new Thickness(0, top, 0, 0); col.Children.Add(c); }
        var title = Ui.Text(d.Title, 19, "Text1", FontWeight.SemiBold, wrap: true); title.VerticalAlignment = VerticalAlignment.Center;
        if (d.Tag is AppItem app) { var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") }; var img = new Image { Source = app.Icon, Width = 44, Height = 44, Margin = new Thickness(0, 0, 14, 0) }; RenderOptions.SetBitmapInterpolationMode(img, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality); Grid.SetColumn(title, 1); head.Children.Add(img); head.Children.Add(title); Add(head, 0); }
        else Add(title, 0);
        var text = Ui.Text(d.Text, 13.5, "Text2", wrap: true); text.LineHeight = 20; Add(text, 12);
        for (int i = 0; i < d.Steps.Length; i++)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var n = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = Ui.Res("Tint"), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 12, 0), Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Ui.Res("TintText"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            var t = Ui.Text(d.Steps[i], 13.5, "Text1", wrap: true); t.LineHeight = 20; t.Margin = new Thickness(0, 2, 0, 0); Grid.SetColumn(t, 1);
            g.Children.Add(n); g.Children.Add(t); Add(g, i == 0 ? 16 : 10);
        }
        if (d.Check != null)
        {
            var c = new CheckBox { Content = Ui.Text(d.Check, 13, "Text1", wrap: true), IsChecked = d.Checked };
            c.IsCheckedChanged += (_, _) => d.Checked = c.IsChecked == true;
            Add(c, 14);
        }
        if (d.Note != null) { var n = Ui.Text(d.Note, 12, "Text3", wrap: true); n.LineHeight = 17; Add(n, 14); }
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal };
        Button focus = null;
        foreach (var (label, kind, run) in d.Buttons)
        {
            var b = Ui.Button(label, kind, () => { if (run() && model.Dialog == d) model.Dialog = null; });
            b.Margin = new Thickness(10, 0, 0, 0); b.MinWidth = 84; b.IsDefault = kind == "primary"; buttons.Children.Add(b);
            if (focus == null || kind == "primary") focus = b;   // never the dangerous one
        }
        Add(buttons, 24);
        dialogLayer.Children.Add(new Border
        {
            MaxWidth = 540, MinWidth = 380, Margin = new Thickness(24), CornerRadius = new CornerRadius(16), Background = Ui.Res("Card"), BorderBrush = Ui.Res("Line2"), BorderThickness = new Thickness(1),
            BoxShadow = BoxShadows.Parse("0 18 50 0 #B3000000"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            // the padding is inside the scrolling part: room for the glow and the focus ring of the buttons
            Child = new ScrollViewer { Content = new Border { Padding = new Thickness(26, 24), Child = col }, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
        });
        Avalonia.Threading.Dispatcher.UIThread.Post(() => focus?.Focus(NavigationMethod.Unspecified));
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;

namespace Creaps.Hub;

public partial class MainWindow : Window
{
    readonly HubModel model;
    public readonly HubView Hub;
    public readonly Overlay Overlay;
    bool quitting;

    public MainWindow() : this(HubModel.Current) { }

    public MainWindow(HubModel model)
    {
        this.model = model;
        AvaloniaXamlLoader.Load(this);
        DataContext = model;
        Hub = this.FindControl<HubView>("Hub");
        Overlay = new Overlay(model);
        this.FindControl<Panel>("Layers").Children.Add(Overlay);
        var settings = this.FindControl<Button>("SettingsButton");
        settings.Click += (_, _) => Overlay.ShowSettings(settings);
        model.MenuRequested += (app, anchor) => { if (anchor != null) Overlay.ShowAppMenu(app, anchor); };

        var beside = this.FindControl<Border>("HubCardOutside");
        beside.PointerPressed += (_, e) => { model.HubCardOpen = false; e.Handled = true; };

        var bar = this.FindControl<Panel>("TitleBar");
        bar.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(bar).Properties.IsLeftButtonPressed || e.Source is Visual v && v.GetSelfAndVisualAncestors().Any(x => x is Button)) return;
            if (e.ClickCount == 2) Zoom();
            else BeginMoveDrag(e);
        };
        // full screen: the Mac's window buttons are not there, so the logo moves to the edge
        var brand = this.FindControl<Control>("Brand");
        SizeChanged += (_, _) => PlaceButtons(); Activated += (_, _) => PlaceButtons(); Deactivated += (_, _) => PlaceButtons(); Opened += (_, _) => PlaceButtons();
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) { PlaceButtons(); Avalonia.Threading.DispatcherTimer.RunOnce(PlaceButtons, TimeSpan.FromSeconds(1.2)); } };   // again after the full-screen animation
        PropertyChanged += (_, e) => { if (e.Property == WindowStateProperty) brand.Margin = new Thickness(WindowState == WindowState.FullScreen ? 32 : 92, 0, 0, 0); };
        SetupMenus();
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        // back from another window (Finder, System Settings, an app): see what changed
        Activated += (_, _) => { if (!model.IsBusy) model.RefreshInstalled(); };
        Opened += (_, _) => FitToScreen();
    }

    void Zoom() { if (WindowState != WindowState.FullScreen) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }

    /// <summary>File and Window at the top of the screen, beside the app's own menu (App.SetupMenu).</summary>
    void SetupMenus()
    {
        var named = new List<(NativeMenuItem item, string key)>();
        NativeMenuItem Item(string key, KeyGesture gesture, Action click) { var i = new NativeMenuItem { Gesture = gesture }; i.Click += (_, _) => click(); named.Add((i, key)); return i; }
        NativeMenuItem Menu(string key, params NativeMenuItem[] items) { var m = new NativeMenu(); foreach (var i in items) m.Add(i); var top = new NativeMenuItem { Menu = m }; named.Add((top, key)); return top; }
        var menu = new NativeMenu
        {
            Menu("bar.file", Item("bar.close", new KeyGesture(Key.W, App.Command), Close)),
            Menu("bar.window", Item("bar.minimize", new KeyGesture(Key.M, App.Command), () => WindowState = WindowState.Minimized), Item("bar.zoom", null, Zoom)),
        };
        void Texts() { foreach (var (i, k) in named) i.Header = L.Get(k); }
        Texts(); L.Changed += Texts;
        NativeMenu.SetMenu(this, menu);
    }

    /// <summary>The system's window buttons in line with the logo (the title bar here is 64 points high).</summary>
    void PlaceButtons()
    {
        void Now() { if (IsVisible && WindowState != WindowState.FullScreen && TryGetPlatformHandle() is { HandleDescriptor: "NSWindow" } h) Native.CenterWindowButtons(h.Handle, 64, 20); }
        if (!OperatingSystem.IsMacOS()) return;
        try { Now(); Avalonia.Threading.Dispatcher.UIThread.Post(Now, Avalonia.Threading.DispatcherPriority.Background); }   // once more after macOS has laid out its part
        catch (Exception e) { Log.Write("window buttons: " + e.Message); }
    }

    /// <summary>The last size, but never larger than the screen.</summary>
    void FitToScreen()
    {
        if (Screens.ScreenFromWindow(this) is not { } s) return;
        double k = DesktopScaling, w = s.WorkingArea.Width / k, h = s.WorkingArea.Height / k;
        if (w < 200 || h < 200 || Width <= w && Height <= h) return;
        MinWidth = Math.Min(MinWidth, w); MinHeight = Math.Min(MinHeight, h);
        Width = Math.Min(Width, w); Height = Math.Min(Height, h);
        Position = new PixelPoint(s.WorkingArea.X + (int)((s.WorkingArea.Width - Width * k) / 2), s.WorkingArea.Y + (int)((s.WorkingArea.Height - Height * k) / 2));
    }

    void OnKey(object sender, KeyEventArgs e)
    {
        bool cmd = (e.KeyModifiers & App.Command) != 0;
        // the menus at the top of the screen have these keys: not twice
        if (cmd && e.Key is Key.W or Key.M or Key.R or Key.OemComma && NativeMenu.GetIsNativeMenuExported(this)) return;
        if (e.Key == Key.Escape && Overlay.CloseTop()) e.Handled = true;
        else if (e.Key == Key.Escape && model.HubCardOpen) { model.HubCardOpen = false; e.Handled = true; }
        else if (cmd && e.Key == Key.W) { Close(); e.Handled = true; }
        else if (cmd && e.Key == Key.M) { WindowState = WindowState.Minimized; e.Handled = true; }
        else if (e.Key == Key.Enter && Overlay.Return()) e.Handled = true;
        else if (Overlay.IsOpen) return;
        else if (cmd && e.Key is Key.Left or Key.OemOpenBrackets) e.Handled = Hub.StepBack();
        else if (cmd && e.Key == Key.R) { model.CheckNow(); e.Handled = true; }
        else if (cmd && e.Key == Key.OemComma) { ShowSettings(); e.Handled = true; }
        else if (!cmd && Hub.HandleKey(e.Key)) e.Handled = true;
    }

    public void ShowSettings() { if (!Overlay.IsOpen) Overlay.ShowSettings(this.FindControl<Button>("SettingsButton")); }

    public void BringToFront()
    {
        leavingFull = false;
        model.CheckIfStale();
        Native.ShowInDock(true);
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Hidden; the Hub stays in the menu bar, without a Dock icon.</summary>
    public void ToMenuBar()
    {
        void Gone() { Hide(); Native.ShowInDock(false); }
        if (WindowState != WindowState.FullScreen) { Gone(); return; }
        // hidden while in full screen, it would leave an empty black space behind
        leavingFull = true;
        WindowState = WindowState.Normal;
        Avalonia.Threading.DispatcherTimer.RunOnce(() => { if (leavingFull) Gone(); leavingFull = false; }, TimeSpan.FromSeconds(1.2));
    }
    bool leavingFull;   // reset when the window is wanted again meanwhile

    /// <summary>Asked to quit (menu, menu bar, macOS shutting down). False while an app is being put in place.</summary>
    public bool MayQuit()
    {
        if (model.IsInstallingNow) { BringToFront(); model.ShowNotice(L.Get("closeBusy")); return false; }
        if (model.IsBusy) { Log.Write("quit: cancelling downloads"); model.CancelAll(); }
        quitting = true;
        return true;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        var state = WindowState;
        if (!quitting && e.CloseReason is not (WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown))
        {
            if (HubSettings.Current.KeepInMenuBar) { e.Cancel = true; ToMenuBar(); }
            else if (!MayQuit()) e.Cancel = true;
        }
        if (state == WindowState.Normal) { HubSettings.Current.Width = Width; HubSettings.Current.Height = Height; HubSettings.Current.Save(); }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e) { base.OnClosed(e); App.Quit(); }
}

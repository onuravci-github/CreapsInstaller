using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Creaps.Hub;

public partial class App : Application
{
    static MainWindow window;
    static bool quitting;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        SetupMenu();   // here, not later: otherwise macOS shows Avalonia's own app menu
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime life)
        {
            var args = life.Args ?? Array.Empty<string>();
            Dispatcher.UIThread.UnhandledException += (_, e) => { Log.Write("error: " + e.Exception); e.Handled = true; HubModel.Current?.ShowNotice(L.Get("err.unexpected")); };
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("fatal: " + e.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (_, e) => { Log.Write("task: " + e.Exception); e.SetObserved(); };
            Log.Write("start: Creaps Hub " + HubInfo.Version + " for Mac (" + MacPackages.Arch + ", " + L.Lang + ")");
            life.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Task.Run(MacInstaller.Recover);

            var model = new HubModel(LoadCatalog());
            window = new MainWindow(model);
            if (HubSettings.Current is { Width: >= 900, Height: >= 560 } s) { window.Width = s.Width; window.Height = s.Height; }
            L.Changed += () => { HubSettings.Current.Language = L.Lang; HubSettings.Current.Save(); NameMenu(); };
            void Dock() => Native.DockBadge(HubModel.BadgeNumber(model.UpdateCount));
            model.UpdatesChanged += Dock;
            LoginItem.AtStart();
            model.Start();

            bool hidden = args.Contains("--minimized");   // at login: only the menu bar icon
            ShowStatusItem(HubSettings.Current.KeepInMenuBar || hidden);
            if (hidden) { Native.ShowInDock(false); DispatcherTimer.RunOnce(() => { if (!window.IsVisible) Native.Deactivate(); }, TimeSpan.FromSeconds(0.5)); }
            else window.Show();
            if (args.FirstOrDefault(a => a.StartsWith("--show=")) is { } show) model.ShowTarget(show["--show=".Length..]);
            if (args.Contains("--updated")) model.ShowNotice(L.F("hub.updated", HubInfo.Version));
            else if (args.Contains("--update-failed")) model.ShowUpdateFailed();
            else if (Sys.Mac && SelfUpdate.Bundle == null && !HubSettings.Current.PlaceHintShown) { HubSettings.Current.PlaceHintShown = true; HubSettings.Current.Save(); model.ShowNotInApplications(); }

            // ⌘Q, macOS shutting down
            life.ShutdownRequested += (_, e) => { if (!quitting && !window.MayQuit()) e.Cancel = true; };
            life.Exit += (_, _) => StatusItem.Hide();
#if LOCAL_TESTS
            // the self-update test: presses the Hub's own "Update", then the main button of the explanation
            if (args.Contains("--test-hub-update"))
                Dispatcher.UIThread.Post(async () =>
                {
                    for (int i = 0; i < 300 && !model.HubUpdateCommand.CanExecute(null); i++) await Task.Delay(100);
                    model.HubUpdateCommand.Execute(null); await Task.Delay(300);
                    Log.Write("test: " + (model.Dialog?.Title ?? "no question")); if (model.Dialog is { } q && q.Buttons[^1].run()) model.Dialog = null;
                });
            // the live test asks this app to quit: did it hear the question, did it leave by itself?
            if (args.Any(a => a.StartsWith("--data=")))
            {
                life.ShutdownRequested += (_, e) => { File.WriteAllText(Path.Combine(Paths.Root, "asked.txt"), "x"); if (args.Contains("--asks")) e.Cancel = true; };
                life.Exit += (_, _) => File.WriteAllText(Path.Combine(Paths.Root, "quit.txt"), "x");
            }
#endif
            // a click on the Dock icon, or opening the Hub again while its window is hidden
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime act) act.Activated += (_, e) =>
            {
                if (e.Kind == ActivationKind.Reopen) window.BringToFront();
                // an app opened the Hub for its update: creapshub://show/Creaps.Tidy
                if (e is ProtocolActivatedEventArgs { Uri: { Scheme: "creapshub", Host: "show" } uri }) { window.BringToFront(); model.ShowTarget(uri.AbsolutePath.Trim('/')); }
            };
        }
        Dispatcher.UIThread.Post(NameMenu);   // Avalonia has added its own items by now
        base.OnFrameworkInitializationCompleted();
    }

    static Catalog LoadCatalog()
    {
        try { return Catalog.Load(); }
        catch (Exception e) { Log.Write("catalog: " + e); throw; }
    }

    /// <summary>The app's own menu at the top left of the screen. The same items stay; only their texts change with the language.</summary>
    void SetupMenu()
    {
        NativeMenuItem Item(string key, KeyGesture gesture, Action click)
        {
            var i = new NativeMenuItem { Gesture = gesture };
            i.Click += (_, _) => click();
            menuItems[key] = i; return i;
        }
        NativeMenu.SetMenu(this, new NativeMenu
        {
            Item("bar.about", null, Native.ShowAbout),
            new NativeMenuItemSeparator(),
            Item("bar.settings", new KeyGesture(Key.OemComma, Command), () => { window?.BringToFront(); window?.ShowSettings(); }),
            Item("bar.check", new KeyGesture(Key.R, Command), () => { window?.BringToFront(); HubModel.Current?.CheckNow(); }),
        });
        NameMenu();
    }
    readonly Dictionary<string, NativeMenuItem> menuItems = new();
    /// <summary>⌘ (Ctrl in the preview on Windows).</summary>
    internal static readonly KeyModifiers Command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    /// <summary>Avalonia adds Services, Hide, Hide Others, Show All and Quit to the same menu, always in English: found once, then named like the rest.</summary>
    internal void NameMenu()
    {
        foreach (var i in NativeMenu.GetMenu(this).Items.OfType<NativeMenuItem>())
        {
            string key = i.Header switch { "Services" => "bar.services", "Hide Others" => "bar.hideOthers", "Show All" => "bar.showAll", "Quit" => "bar.quit", _ => i.Header == "Hide " + Name ? "bar.hide" : null };
            if (key == null || !menuItems.TryAdd(key, i)) continue;
            if (key == "bar.hideOthers") i.Gesture = new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt);   // Avalonia gives it ⌥⌘Q
        }
        foreach (var (key, i) in menuItems) i.Header = L.Get(key);
    }

    public static void ShowStatusItem(bool on) { if (on) StatusItem.Show(); else StatusItem.Hide(); }

    public static void OpenHub() => window?.BringToFront();

    public static void Quit()
    {
        if (quitting || window == null || !window.MayQuit()) return;
        quitting = true;
        (Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}

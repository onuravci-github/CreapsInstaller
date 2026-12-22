using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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
            L.Changed += () => { HubSettings.Current.Language = L.Lang; HubSettings.Current.Save(); SetupMenu(); };
            LoginItem.AtStart();
            model.Start();

            bool hidden = args.Contains("--minimized");   // at login: only the menu bar icon
            ShowStatusItem(HubSettings.Current.KeepInMenuBar || hidden);
            if (hidden) { Native.ShowInDock(false); DispatcherTimer.RunOnce(() => { if (!window.IsVisible) Native.Deactivate(); }, TimeSpan.FromSeconds(0.5)); }
            else window.Show();
            if (args.Contains("--updated")) model.ShowNotice(L.F("hub.updated", HubInfo.Version));
            else if (args.Contains("--update-failed")) model.ShowUpdateFailed();
            else if (Sys.Mac && SelfUpdate.Bundle == null && !HubSettings.Current.PlaceHintShown) { HubSettings.Current.PlaceHintShown = true; HubSettings.Current.Save(); model.ShowNotInApplications(); }

            // ⌘Q, macOS shutting down
            life.ShutdownRequested += (_, e) => { if (!quitting && !window.MayQuit()) e.Cancel = true; };
            life.Exit += (_, _) => StatusItem.Hide();
#if LOCAL_TESTS
            // the live test asks this app to quit: did it hear the question, did it leave by itself?
            if (args.Any(a => a.StartsWith("--data=")))
            {
                life.ShutdownRequested += (_, e) => { File.WriteAllText(Path.Combine(Paths.Root, "asked.txt"), "x"); if (args.Contains("--asks")) e.Cancel = true; };
                life.Exit += (_, _) => File.WriteAllText(Path.Combine(Paths.Root, "quit.txt"), "x");
            }
#endif
            // a click on the Dock icon, or opening the Hub again while its window is hidden
            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime act) act.Activated += (_, e) => { if (e.Kind == ActivationKind.Reopen) window.BringToFront(); };
        }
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
        if (menuItems == null)
        {
            menuItems = new[] { new NativeMenuItem(), new NativeMenuItem() };
            menuItems[0].Click += (_, _) => { window?.BringToFront(); window?.ShowSettings(); };
            menuItems[1].Click += (_, _) => { window?.BringToFront(); HubModel.Current?.CheckNow(); };
            NativeMenu.SetMenu(this, new NativeMenu { menuItems[0], menuItems[1] });
        }
        menuItems[0].Header = L.Get("settings") + "…"; menuItems[1].Header = L.Get("tray.check");
    }
    NativeMenuItem[] menuItems;

    public static void ShowStatusItem(bool on) { if (on) StatusItem.Show(); else StatusItem.Hide(); }

    public static void OpenHub() => window?.BringToFront();

    public static void Quit()
    {
        if (quitting || window == null || !window.MayQuit()) return;
        quitting = true;
        (Current.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}

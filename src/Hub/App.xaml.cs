using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>
    /// CreapsHub.exe                  the Hub
    ///   --minimized                  start minimized (used by "Start with Windows")
    ///   --uninstall [--quiet]        remove the Hub itself (Windows' Installed apps runs this)
    ///   --installed-from=path        internal: the copy that installed this one (moved to the Recycle Bin if in Downloads)
    ///   --show=Creaps.Tidy|hub       show this app's update (or the Hub's own); without it: the app that started the Hub (see Opener)
    ///   --lang=en|tr                 language (default: Windows' language)
    ///   --run-setups ...             internal: the elevated side that runs verified setups (see Runner)
    ///   --shot=file.png [--flyout] [--hover=App] [--open=App] [--tab=news] [--lightbox=n] [--wait=ms]
    ///                                renders the window off-screen into a PNG (design checks), then exits
    /// Test builds only: --catalog=file, --api=http://localhost:port, --sandbox=dir, --root=dir (instead of %LOCALAPPDATA%\Creaps\Hub),
    ///                  --test-install=App --out=file
    /// </summary>
    public partial class App : Application
    {
        Mutex single;
        EventWaitHandle showEvent;
        static string ShowEventName => "Creaps.Hub.Show." + Environment.UserName + InstanceSuffix;
        /// <summary>A test Hub with its own --root is its own instance (doesn't hand over to the real one).</summary>
        static string InstanceSuffix => DefaultRoot ? "" : "." + ((uint)Paths.Root.ToLowerInvariant().GetHashCode()).ToString("x");
        static bool DefaultRoot => string.Equals(Paths.Root, Paths.DefaultRoot, StringComparison.OrdinalIgnoreCase);

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            var args = e.Args;
            string Arg(string k) => args.FirstOrDefault(a => a.StartsWith("--" + k + "="))?.Substring(k.Length + 3);

            if (args.Contains("--run-setups"))
            {
                int code = 1;
                try { code = Runner.Run(args); } catch (Exception x) { Log.Write("runner: " + x); }
                Shutdown(code);
                return;
            }

            if (args.Contains("--uninstall"))
            {
                Shutdown(SelfInstall.Uninstall(args.Contains("--quiet")));
                return;
            }

            DispatcherUnhandledException += (s, x) => { Log.Write("error: " + x.Exception); x.Handled = true; HubModel.Current?.ShowNotice(L.Get("err.download")); };
            AppDomain.CurrentDomain.UnhandledException += (s, x) => Log.Write("fatal: " + x.ExceptionObject);
            TaskScheduler.UnobservedTaskException += (s, x) => { Log.Write("task: " + x.Exception); x.SetObserved(); };

            if (Arg("lang") != null) L.Lang = Arg("lang") == "tr" ? "tr" : "en";
            string shot = Arg("shot");
            string catalogFile = null, testInstall = null;
#if LOCAL_TESTS || TEST_HOOKS
            catalogFile = Arg("catalog");
            if (Arg("root") != null) Paths.Root = Arg("root");
            testInstall = Arg("test-install");
            var api = Arg("api");
            if (api != null && (api.StartsWith("http://localhost:") || api.StartsWith("http://127.0.0.1:"))) { UpdateCheck.ApiBase = api; UpdateCheck.DownloadBase = api; }
#endif
            // One Hub at a time: a second start brings the first one to the front.
            if (shot == null && testInstall == null)
            {
                // Started from Downloads (or anywhere but its home): install there, start that copy, quit.
                if (DefaultRoot && SelfInstall.Run(args)) { Shutdown(0); return; }
                single = new Mutex(true, "Creaps.Hub." + Environment.UserName + InstanceSuffix, out bool first);
                // Started by a self-update: the old Hub is still closing, so wait for it (up to 20 s) instead of
                // handing over to it and quitting; otherwise no Hub is left open after an update.
                if (!first && args.Contains("--updated"))
                {
                    try { first = single.WaitOne(TimeSpan.FromSeconds(20)); }
                    catch (AbandonedMutexException) { first = true; }
                    Log.Write("updated: waited for the old Hub -> " + (first ? "ok" : "timed out"));
                }
                if (!first)
                {
                    AllowSetForegroundWindow(-1);
                    Opener.Leave(Opener.Find(args));
                    try { using (var ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set(); } catch { }
                    foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Paths.Exe)))
                        if (p.Id != Process.GetCurrentProcess().Id && p.MainWindowHandle != IntPtr.Zero) { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); }
                    Shutdown(0);
                    return;
                }
                SelfUpdate.CleanUp();
                showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            }
            Log.Write("start: Creaps Hub " + HubInfo.Version + " (" + L.Lang + ")");

            Catalog catalog;
            try { catalog = Catalog.Load(catalogFile); }
            catch (Exception x) { Log.Write("catalog: " + x); catalog = Catalog.Load(); }
            var model = new HubModel(catalog);
#if LOCAL_TESTS || TEST_HOOKS
            model.Sandbox = Arg("sandbox");
            if (model.Sandbox != null) InstalledInfo.SandboxKey = (Environment.GetEnvironmentVariable("CREAPS_SANDBOX_KEY") ?? "").Trim('\\');
            if (testInstall != null) { TestInstall(model, testInstall, Arg("out")); return; }
#endif
            var w = new MainWindow(model);
            MainWindow = w;
            w.Closed += (s, x) => Shutdown(0);
            model.Start();
            if (shot == null)
            {
                if (showEvent != null)
                    ThreadPool.RegisterWaitForSingleObject(showEvent, (st, to) => Dispatcher.BeginInvoke(new Action(() => { w.ShowFromTray(); model.ShowTarget(Opener.Take()); })), null, -1, false);
                if (args.Contains("--minimized") && SettingsMenu.TrayOnClose) { w.ToTray(); return; }   // starts in the tray only
                if (args.Contains("--minimized")) { w.WindowState = WindowState.Minimized; w.ShowActivated = false; }
#if LOCAL_TESTS || TEST_HOOKS
                if (args.Contains("--offscreen")) { w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -30000; w.Top = -30000; w.ShowActivated = false; }   // only its taskbar button is seen
#endif
                w.Show();
                if (args.Contains("--updated")) model.ShowNotice(L.F("hub.updated", HubInfo.Version));
                else if (!args.Contains("--minimized")) model.ShowTarget(Opener.Find(args));
#if LOCAL_TESTS || TEST_HOOKS
                if (args.Contains("--test-hub-update")) TestHubUpdate(model);
#endif
                return;
            }

            // Screenshot: off-screen, after release info and images had time to arrive.
            w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -30000; w.Top = -30000; w.ShowInTaskbar = false; w.ShowActivated = false;
            w.Show();
            int wait = int.TryParse(Arg("wait"), out int ms) ? ms : 6000;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                var t0 = DateTime.UtcNow;
                while (model.Checking && (DateTime.UtcNow - t0).TotalMilliseconds < 20000) await Task.Delay(200);
                string hover = Arg("hover");
                var hc = model.Apps.FirstOrDefault(x => x.Name == hover);
                if (hc != null && w.Hub.Cards.CardOf(hc) is FrameworkElement card)
                    card.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent });
                string open = Arg("open");
                if (open != null)
                {
                    var app = model.Apps.FirstOrDefault(x => x.Name == open);
                    if (app != null)
                    {
                        w.Hub.UpdateLayout();
                        _ = app.Screens.Select(sc => sc.Thumb).ToList();
                        w.Hub.Open(app, w.Hub.Cards.MediaOf(app), animate: false);
                        w.Hub.T = 1;
                        if (Arg("tab") == "news") model.WhatsNewTab = true;
                        if (int.TryParse(Arg("lightbox"), out int lb)) { model.Lightbox = lb; _ = model.LightboxItem?.Full; }
                    }
                }
                await Task.Delay(wait);
                if (args.Contains("--hubcard")) model.HubCardOpen = true;
#if LOCAL_TESTS || TEST_HOOKS
                if (Arg("hubstate") != null) model.TestHubState(Arg("hubstate"));
                if (Arg("show") != null) { model.ShowTarget(Arg("show")); await Task.Delay(1200); }
                if (args.Contains("--badges")) { ShotBadges(shot); Shutdown(0); return; }
#endif
                if (args.Contains("--flyout")) { ShotFlyout(model, shot); Shutdown(0); return; }
                w.UpdateLayout();
                var rtb = new RenderTargetBitmap((int)w.ActualWidth, (int)w.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(w);
                var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shot)));
                using (var fs = File.Create(shot)) enc.Save(fs);
                Shutdown(0);
            }));
        }

        /// <summary>Screenshot of the tray panel over a desktop-like background, as it looks above the taskbar.</summary>
        void ShotFlyout(HubModel model, string shot)
        {
            var f = new TrayFlyout(model, () => { }) { Left = -30000, Top = -30000, ShowActivated = false };
            f.Show(); f.UpdateLayout();
            int pw = (int)f.ActualWidth + 120, ph = (int)f.ActualHeight + 90;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x2B, 0x4C, 0x7E), Color.FromRgb(0x6A, 0x3D, 0x8C), 35), null, new Rect(0, 0, pw, ph));
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(0xF0, 0x1B, 0x1C, 0x22)), null, new Rect(0, ph - 48, pw, 48));   // taskbar
                dc.DrawRectangle(new VisualBrush(f.Panel), null, new Rect(pw - f.ActualWidth - 8, ph - 48 - f.ActualHeight + 4, f.ActualWidth, f.ActualHeight));
            }
            var rtb = new RenderTargetBitmap(pw, ph, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(shot)));
            using (var fs = File.Create(shot)) enc.Save(fs);
            f.Close();
        }

#if LOCAL_TESTS || TEST_HOOKS
        /// <summary>The badges for 0 to 12 updates: tray icon at 100, 125, 150 and 200 %, taskbar badge; each as it is and four times larger.</summary>
        static void ShotBadges(string shot)
        {
            using (var bmp = new System.Drawing.Bitmap(1040, 620))
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                g.Clear(System.Drawing.Color.FromArgb(0x1B, 0x1C, 0x22)); g.FillRectangle(System.Drawing.Brushes.WhiteSmoke, 0, 310, 1040, 310);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor; g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                int[] counts = { 0, 1, 3, 9, 12 };
                for (int half = 0; half < 2; half++)
                    for (int c = 0; c < counts.Length; c++)
                    {
                        int x = 10 + c * 205, y = 10 + half * 310;
                        foreach (int size in new[] { 16, 20, 24, 32 })
                            using (var i = UpdateBadge.Tray(counts[c], size)) using (var b = i.ToBitmap())
                            { g.DrawImage(b, new System.Drawing.Rectangle(x, y, size, size)); if (size < 32) g.DrawImage(b, new System.Drawing.Rectangle(x + 40, y, size * 4, size * 4)); y += size < 32 ? size * 4 + 8 : 0; }
                        var o = UpdateBadge.Taskbar(counts[c]);
                        if (o == null) continue;
                        var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) dc.DrawImage(o, new Rect(0, 0, 16, 16));
                        var rtb = new RenderTargetBitmap(16, 16, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
                        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb)); var ms = new MemoryStream(); enc.Save(ms);
                        using (var b = new System.Drawing.Bitmap(ms)) { g.DrawImage(b, new System.Drawing.Rectangle(x + 145, y - 100, 16, 16)); g.DrawImage(b, new System.Drawing.Rectangle(x + 140, y - 75, 48, 48)); }
                    }
                bmp.Save(shot);
            }
        }

        /// <summary>Test: presses the Hub's own "Update" as soon as it is offered.</summary>
        static async void TestHubUpdate(HubModel model)
        {
            for (int i = 0; i < 300 && !model.HubUpdateCommand.CanExecute(null); i++) await Task.Delay(100);
            model.HubCardOpen = true;
            model.HubUpdateCommand.Execute(null);
        }

        /// <summary>Test: install one app through the whole Hub pipeline (release check, download, verify, runner), headless.</summary>
        void TestInstall(HubModel model, string name, string outFile)
        {
            Dispatcher.BeginInvoke(new Action(async () =>
            {
                var lines = new System.Collections.Generic.List<string>();
                model.Start();
                var t0 = DateTime.UtcNow;
                while (model.Checking && (DateTime.UtcNow - t0).TotalSeconds < 30) await Task.Delay(100);
                var app = model.Apps.FirstOrDefault(a => a.Name == name);
                lines.Add("release=" + app?.Release?.Version);
                if (app?.Release != null)
                {
                    var phases = new System.Collections.Generic.List<string>();
                    app.PropertyChanged += (s, x) => { var p = app.Phase.ToString(); if (phases.Count == 0 || phases[phases.Count - 1] != p) phases.Add(p); };
                    model.Install(new[] { app });
                    t0 = DateTime.UtcNow;
                    while ((app.Busy || model.IsBusy) && (DateTime.UtcNow - t0).TotalSeconds < 120) await Task.Delay(100);
                    await model.Relaunching;
                    lines.Add("phases=" + string.Join(",", phases));
                    lines.Add("message=" + app.Message);
                    lines.Add("error=" + app.MessageIsError);
                }
                File.WriteAllLines(outFile, lines);
                Shutdown(0);
            }));
        }
#endif

        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    }
}

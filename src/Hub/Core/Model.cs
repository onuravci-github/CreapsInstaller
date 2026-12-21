using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Creaps.Updates;

namespace Creaps.Hub
{
    public enum AppState { NotInstalled, Installed, UpdateAvailable, Installing }

    /// <summary>Where an app is in an install or update.</summary>
    public enum Phase { None, Queued, Downloading, Verifying, Permission, Waiting, Installing }

    public sealed class FeatureView
    {
        public string Glyph { get; set; }
        public string Title { get; set; }
        public string Text { get; set; }
    }

    /// <summary>One app: catalog data + what is installed + the latest release + a running install.</summary>
    public sealed class AppItem : Notify
    {
        public CatalogApp C { get; }
        readonly Dictionary<string, List<Screenshot>> screens = new Dictionary<string, List<Screenshot>>();

        public AppItem(CatalogApp c, HubModel hub)
        {
            C = c;
            Icon = Images.Resource(c.Name + ".png");
            Poster = Images.Resource(c.Name + "-poster.jpg");
            Color glow;
            try { glow = (Color)ColorConverter.ConvertFromString(c.Glow); } catch { glow = Color.FromRgb(0x6E, 0x8D, 0xFF); }
            GlowBrush = new RadialGradientBrush(Color.FromArgb(0x55, glow.R, glow.G, glow.B), Color.FromArgb(0, glow.R, glow.G, glow.B));
            GlowBrush.Freeze();
            ActionCommand = new Command(_ => hub.Action(this), () => ActionEnabled);
            CancelCommand = new Command(_ => hub.Cancel(this), () => CanCancel);
            MoreCommand = new Command(p => hub.ShowMenu(this, p as FrameworkElement));
            OpenCommand = new Command(_ => hub.Open(this), () => installed?.Exe != null);
        }

        /// <summary>Opens the installed app (the tray panel).</summary>
        public Command OpenCommand { get; }
        public string OpenTip => L.F("openApp", C.Name);

        public string Name => C.Name;
        public ImageSource Icon { get; }
        public ImageSource Poster { get; }
        public bool HasPoster => Poster != null;
        public Brush GlowBrush { get; }
        public string Description => L.Pick(C.Description);
        public string LongDescription => L.Pick(C.About);
        public List<FeatureView> Features => C.Features.Select(f => new FeatureView { Glyph = f.Glyph, Title = L.Pick(f.Title), Text = L.Pick(f.Text) }).ToList();

        /// <summary>The app's own screenshots (its repository's docs\ folder) in the current language.</summary>
        public List<Screenshot> Screens
        {
            get
            {
                string lang = C.Screenshots.ContainsKey(L.Lang) ? L.Lang : "en";
                if (!screens.TryGetValue(lang, out var list))
                {
                    list = (C.Screenshots.TryGetValue(lang, out var files) ? files : new List<string>()).Take(4).Select(f => new Screenshot(C.RawUrl(f))).ToList();
                    screens[lang] = list;
                }
                return list;
            }
        }
        public bool HasScreens => Screens.Count > 0;
        public string VideoUrl => string.IsNullOrEmpty(C.Video) ? null : C.RawUrl(C.Video);
        public bool HasVideo => VideoUrl != null;

        // ---- Installed / latest ----
        InstalledInfo installed; ReleaseInfo release;
        public InstalledInfo Installed { get => installed; set { installed = value; RaiseAll(); } }
        public ReleaseInfo Release { get => release; set { release = value; RaiseAll(); } }

        // ---- A running install ----
        Phase phase; double progress; string message; bool messageIsError; string warning;
        public CancellationTokenSource Cts;
        public bool WasInstalled;
        /// <summary>Copies of the app that were running when its setup started (opened again after an update).</summary>
        public List<Restart.Running> RunningBefore;
        public Phase Phase { get => phase; set { phase = value; RaiseAll(); } }
        public double Progress { get => progress; set { if (Math.Abs(progress - value) < 0.002) return; progress = value; Raise(nameof(Progress)); Raise(nameof(StatusText)); } }
        public string Message { get => message; set { message = value; RaiseAll(); } }
        public bool MessageIsError { get => messageIsError; set { messageIsError = value; Raise(nameof(MessageIsError)); } }
        /// <summary>A conflicting program is running (Bridge: the old Kopru).</summary>
        public string Warning { get => warning; set { if (warning == value) return; warning = value; Raise(nameof(Warning)); Raise(nameof(HasWarning)); } }
        public bool HasWarning => !string.IsNullOrEmpty(warning);

        public bool Busy => phase != Phase.None;
        public bool CanCancel => phase == Phase.Queued || phase == Phase.Downloading || phase == Phase.Verifying;

        public AppState State =>
            Busy ? AppState.Installing :
            installed == null ? AppState.NotInstalled :
            release != null && UpdateCheck.CompareVersions(release.Version, installed.Version) > 0 ? AppState.UpdateAvailable :
            AppState.Installed;

        public bool HasUpdate => State == AppState.UpdateAvailable;
        public bool IsInstalling => Busy;
        public bool IsInstalled => installed != null;
        public bool ActionEnabled => !Busy && (installed != null ? (HasUpdate || installed.Exe != null) : release != null);
        public string ActionText => State == AppState.NotInstalled ? L.Get("install") : State == AppState.UpdateAvailable ? L.Get("update") : L.Get("open");
        /// <summary>Install/Update are the brand gradient; Open is quieter.</summary>
        public bool ActionIsPrimary => State == AppState.NotInstalled || State == AppState.UpdateAvailable;

        public string StatusText
        {
            get
            {
                switch (phase)
                {
                    case Phase.Queued: case Phase.Waiting: return L.Get("queued");
                    case Phase.Downloading: return L.F("downloading", (int)(progress / 0.7 * 100));
                    case Phase.Verifying: return L.Get("verifying");
                    case Phase.Permission: return L.Get("permission");
                    case Phase.Installing: return L.Get("installing");
                }
                if (!string.IsNullOrEmpty(message)) return message;
                if (installed != null) return L.F("installed", installed.Version);
                return release == null ? L.Get("unavailable") : L.Get("notInstalled");
            }
        }
        public bool StatusIsError => !Busy && messageIsError && !string.IsNullOrEmpty(message);
        public string BadgeText => release == null ? "" : L.F("ready", release.Version);
        public string VersionLine => installed != null ? (HasUpdate ? installed.Version + "  →  " + release.Version : installed.Version) : release?.Version ?? "—";
        public string SizeText => L.Size(release?.Size ?? 0);
        public string RequiresText => L.Pick(HubModel.Current?.Catalog.Requires) is string r && r.Length > 0 ? r : "Windows 10/11";
        public string[] Notes { get { var n = release?.Notes(); return n == null || n.Length == 0 ? new[] { L.Get("nonotes") } : n; } }
        public string WhatsNewTitle => release == null ? L.Get("whatsnew") : L.F("whatsnewIn", release.Version);

        public string CancelText => L.Get("cancel");
        public string FeaturesText => L.Get("features");
        public string WhatsNewText => L.Get("whatsnew");
        public string WatchText => L.Get("watch");
        public string BackText => L.Get("back");
        public string T_Version => L.Get("version");
        public string T_Size => L.Get("size");
        public string T_Requires => L.Get("requires");

        public Command ActionCommand { get; }
        public Command CancelCommand { get; }
        public Command MoreCommand { get; }
    }

    public sealed class HubModel : Notify
    {
        public static HubModel Current;
        public Catalog Catalog { get; }
        public ObservableCollection<AppItem> Apps { get; } = new ObservableCollection<AppItem>();
        /// <summary>Test installs: passed on to the setups, no administrator prompt.</summary>
        public string Sandbox;
        /// <summary>Raised to show an app's page (true: on the What's new tab).</summary>
        public event Action<AppItem, bool> OpenPageRequested;
        /// <summary>Raised to show the ⋯ menu of an app next to the clicked button.</summary>
        public event Action<AppItem, FrameworkElement> MenuRequested;

        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        DateTime lastConflictCheck, watchUninstallUntil;

        public HubModel(Catalog catalog)
        {
            Current = this;
            Catalog = catalog;
            foreach (var c in catalog.Apps) Apps.Add(new AppItem(c, this));
            InstallAllCommand = new Command(_ => Install(Apps.Where(a => a.State == AppState.NotInstalled || a.HasUpdate).ToList()), () => Apps.Any(a => !a.Busy && (a.HasUpdate || (a.State == AppState.NotInstalled && a.Release != null))));
            UpdateAllCommand = new Command(_ => Install(Apps.Where(a => a.HasUpdate).ToList()), () => Apps.Any(a => a.HasUpdate && !a.Busy));
            LangCommand = new Command(_ => L.Set(L.Lang == "tr" ? "en" : "tr"));
            HubUpdateCommand = new Command(_ => ApplyHubUpdate(), () => hubUpdate != null && !hubUpdating);
            L.Changed += () => { foreach (var a in Apps) a.RaiseAll(); RaiseAll(); };
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        // ---------------- Start-up and refresh ----------------

        public void Start()
        {
            RefreshInstalled();
            Task.Run(() => { var fresh = Catalog.Refresh(); if (fresh != null) Ui(() => AddNewApps(fresh)); });
            CheckAll();
            // The Hub can stay in the tray for days: look again every 3 hours.
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(3) };
            t.Tick += (s, e) => CheckAll();
            t.Start();
        }

        /// <summary>Apps added to the catalog since the saved copy was read: shown now, not on the next start.</summary>
        void AddNewApps(Catalog fresh)
        {
            var added = fresh.Apps.Where(c => !Apps.Any(a => a.C.Id == c.Id)).ToList();
            if (added.Count == 0) return;
            var items = added.Select(c => new AppItem(c, this)).ToList();
            foreach (var a in items) Apps.Add(a);
            Log.Write("catalog: new apps shown: " + string.Join(", ", added.Select(c => c.Name)));
            RefreshInstalled();
            // their releases (a check already running wouldn't include them)
            foreach (var a in items) Task.Run(() => { var r = Releases.Latest(a.C.Repo, a.C.Name, out _); Ui(() => { a.Release = r; RaiseCounts(); }); });
        }

        DateTime lastCheckAll;

        /// <summary>Apps' releases and the Hub's own update.</summary>
        public void CheckAll()
        {
            lastCheckAll = DateTime.UtcNow;
            CheckReleases();
            Task.Run(() => { var f = SelfUpdate.Check(Catalog.HubRepo); if (f != null) Ui(() => { hubUpdate = f; RaiseAll(); }); });
        }

        /// <summary>Back from the tray: check again if the last check is over 30 minutes old.</summary>
        public void CheckIfStale() { if ((DateTime.UtcNow - lastCheckAll).TotalMinutes > 30 && !IsBusy) CheckAll(); }

        public void RefreshInstalled()
        {
            foreach (var a in Apps) if (!a.Busy) a.Installed = InstalledInfo.Find(a.C.Id);
            CheckConflicts();
            RaiseCounts();
        }

        void CheckConflicts()
        {
            lastConflictCheck = DateTime.UtcNow;
            foreach (var a in Apps)
            {
                string w = null;
                foreach (var c in a.C.Conflicts)
                {
                    var name = Path.GetFileNameWithoutExtension(c.Process ?? "");
                    if (name.Length == 0) continue;
                    var ps = Process.GetProcessesByName(name);
                    foreach (var p in ps) p.Dispose();
                    if (ps.Length > 0) { w = L.Pick(c.Message); break; }
                }
                a.Warning = w;
            }
        }

        bool checking, offline;
        public bool Checking { get => checking; set { checking = value; RaiseCounts(); } }

        public void CheckReleases()
        {
            if (checking) return;
            Checking = true;
            Task.Run(() =>
            {
                bool off = false;
                Parallel.ForEach(Apps.ToList(), new ParallelOptions { MaxDegreeOfParallelism = 4 }, a =>
                {
                    var r = Releases.Latest(a.C.Repo, a.C.Name, out var result);
                    if (result == Releases.Result.Offline || result == Releases.Result.RateLimited) off = true;
                    Ui(() => a.Release = r);
                });
                Ui(() => { offline = off; Checking = false; });
            });
        }

        public void RaiseCounts()
        {
            Raise(nameof(Summary)); Raise(nameof(UpdateAllText)); Raise(nameof(HasUpdates)); Raise(nameof(CanInstallAll)); Raise(nameof(IsBusy));
            RaiseInstalledStrip();
            CommandManager_Requery();
        }

        // ---------------- Installed apps (the tray panel) ----------------

        string stripKey;
        /// <summary>Installed apps that can be opened (tiles in the tray panel, click opens).</summary>
        public List<AppItem> InstalledApps => Apps.Where(a => a.Installed?.Exe != null).ToList();
        public bool HasInstalledApps => Apps.Any(a => a.Installed?.Exe != null);
        void RaiseInstalledStrip()
        {
            var key = string.Join("|", Apps.Where(a => a.Installed?.Exe != null).Select(a => a.C.Id));
            if (key == stripKey) return;
            stripKey = key;
            Raise(nameof(InstalledApps)); Raise(nameof(HasInstalledApps));
        }
        static void CommandManager_Requery() => System.Windows.Input.CommandManager.InvalidateRequerySuggested();

        // ---------------- Actions ----------------

        public void Action(AppItem a)
        {
            switch (a.State)
            {
                case AppState.NotInstalled: case AppState.UpdateAvailable: Install(new List<AppItem> { a }); break;
                case AppState.Installed: Open(a); break;
            }
        }

        public void Open(AppItem a)
        {
            if (a.Installed?.Exe == null) return;
            try
            {
                Process.Start(new ProcessStartInfo(a.Installed.Exe) { UseShellExecute = true, WorkingDirectory = a.Installed.Dir });
                Log.Write("open: " + a.Installed.Exe);
            }
            catch (Exception e) { Log.Write("open: " + e.Message); a.MessageIsError = true; a.Message = L.Get("err.open"); }
        }

        public void OpenFolder(AppItem a)
        {
            if (a.Installed == null) return;
            try { Process.Start(new ProcessStartInfo("explorer.exe", Runner.Quote(a.Installed.Dir)) { UseShellExecute = true }); } catch (Exception e) { Log.Write("folder: " + e.Message); }
        }

        /// <summary>The app's own uninstaller (its window, its confirmation, its administrator prompt).</summary>
        public void Uninstall(AppItem a)
        {
            if (a.Installed == null || !File.Exists(a.Installed.SetupExe)) return;
            try
            {
                Process.Start(new ProcessStartInfo(a.Installed.SetupExe, "--uninstall /lang=" + L.Lang) { UseShellExecute = true });
                watchUninstallUntil = DateTime.UtcNow.AddMinutes(5);
                Log.Write("uninstall: started " + a.Installed.SetupExe);
            }
            catch (Exception e) { Log.Write("uninstall: " + e.Message); }
        }

        public void ShowWhatsNew(AppItem a) => OpenPageRequested?.Invoke(a, true);
        public void ShowMenu(AppItem a, FrameworkElement anchor) => MenuRequested?.Invoke(a, anchor);

        public void Cancel(AppItem a)
        {
            if (!a.CanCancel) return;
            a.Cts?.Cancel();
            if (a.Phase == Phase.Queued) { a.Phase = Phase.None; a.Progress = 0; }
        }

        // ---------------- Installs ----------------

        readonly List<AppItem> queue = new List<AppItem>();
        bool working;
        public bool IsBusy => Apps.Any(a => a.Busy);
        /// <summary>Setups are running (with administrator rights): the Hub must stay open until they finish.</summary>
        public bool IsInstallingNow => Apps.Any(a => a.Phase == Phase.Permission || a.Phase == Phase.Installing || (a.Phase == Phase.Waiting && runnerActive));
        bool runnerActive;

        /// <summary>Closing during downloads: they are cancelled.</summary>
        public void CancelAll()
        {
            foreach (var a in Apps.Where(x => x.CanCancel)) Cancel(a);
            queue.Clear();
        }

        /// <summary>Queues installs/updates: each is downloaded and verified, then all ready ones run with one administrator prompt.</summary>
        public void Install(IList<AppItem> apps)
        {
            Log.Write("install: requested " + string.Join(", ", apps.Select(x => x.Name + " " + (x.Installed?.Version ?? "-") + (x.Installed?.PerUser == true ? " (per-user)" : "") + " -> " + (x.Release?.Version ?? "no release") + (x.Busy ? " [busy]" : ""))));
            foreach (var a in apps.Where(x => !x.Busy && x.Release != null))
            {
                a.Message = null; a.MessageIsError = false;
                a.WasInstalled = a.Installed != null;
                a.Cts = new CancellationTokenSource();
                a.Progress = 0;
                a.Phase = Phase.Queued;
                queue.Add(a);
            }
            RaiseCounts();
            if (!working) Work();
        }

        async void Work()
        {
            working = true;
            try
            {
                while (queue.Count > 0)
                {
                    var batch = queue.ToList();
                    queue.Clear();
                    var jobs = new List<(AppItem app, SetupJob job)>();
                    foreach (var a in batch)
                    {
                        if (a.Phase != Phase.Queued) continue;   // cancelled while waiting
                        var job = await Download(a);
                        if (job != null) { jobs.Add((a, job)); a.Phase = Phase.Waiting; }
                    }
                    // Anything queued while downloading joins this batch, so it shares the administrator prompt.
                    while (queue.Count > 0)
                    {
                        var more = queue.ToList(); queue.Clear();
                        foreach (var a in more)
                        {
                            if (a.Phase != Phase.Queued) continue;
                            var job = await Download(a);
                            if (job != null) { jobs.Add((a, job)); a.Phase = Phase.Waiting; }
                        }
                    }
                    if (jobs.Count > 0) await RunSetups(jobs);
                }
            }
            finally { working = false; RaiseCounts(); }
        }

        async Task<SetupJob> Download(AppItem a)
        {
            var r = a.Release;
            var ct = a.Cts.Token;
            string folder = Paths.Dir(Path.Combine(Paths.Downloads, Guid.NewGuid().ToString("N").Substring(0, 8)));
            string file = Path.Combine(folder, r.SetupName), sha = file + ".sha256";
            a.Phase = Phase.Downloading;
            Log.Write("download: " + r.SetupUrl + " (" + r.Size + " bytes)");
            int lastQuarter = 0;
            try
            {
                string hash = await Task.Run(() =>
                {
                    UpdateCheck.Download(r.ShaUrl, sha, Net.UserAgent, null, () => ct.IsCancellationRequested);
                    UpdateCheck.Download(r.SetupUrl, file, Net.UserAgent, (got, total) =>
                    {
                        if (total <= 0) return;
                        int q = (int)(4 * got / total);
                        if (q > lastQuarter) { lastQuarter = q; Log.Write("download: " + r.SetupName + " " + q * 25 + "%"); }
                        Ui(() => a.Progress = 0.7 * got / total);
                    }, () => ct.IsCancellationRequested);
                    ct.ThrowIfCancellationRequested();
                    Ui(() => a.Phase = Phase.Verifying);
                    string expected = UpdateCheck.ExpectedHash(File.ReadAllText(sha), r.SetupName);
                    string actual = UpdateCheck.HexSha256(file);
                    Log.Write("download: " + r.SetupName + " sha256 expected " + expected + ", got " + actual);
                    return expected != null && expected == actual ? actual : null;
                });
                if (hash == null) { Fail(a, L.Get("err.hash")); TryDelete(folder); return null; }
                a.Progress = 0.72;
                return new SetupJob { File = file, Sha256 = hash, Desktop = !a.WasInstalled, Interactive = !a.WasInstalled };
            }
            catch (Exception e)
            {
                TryDelete(folder);
                if (ct.IsCancellationRequested || e is OperationCanceledException) { Log.Write("download: " + r.SetupName + " cancelled"); a.Phase = Phase.None; a.Progress = 0; a.MessageIsError = false; a.Message = L.Get("err.cancelled"); return null; }
                Log.Write("download: " + r.SetupUrl + ": " + e.Message);
                Fail(a, L.Get(e is System.Net.WebException we && we.Response == null ? "err.offline" : "err.download"));
                return null;
            }
        }

        async Task RunSetups(List<(AppItem app, SetupJob job)> jobs)
        {
            foreach (var (a, _) in jobs) a.Phase = Phase.Permission;
            runnerActive = true;
            try { await RunSetupsCore(jobs); } finally { runnerActive = false; }
        }

        async Task RunSetupsCore(List<(AppItem app, SetupJob job)> jobs)
        {
            string status = Path.Combine(Paths.Downloads, "status-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".txt");
            File.WriteAllText(status, "");
            // The setups close the apps they update; note what was running (and how it was started) to open it again after.
            foreach (var (a, _) in jobs) a.RunningBefore = Restart.Snapshot(a.Installed?.Dir);
            Log.Write("install: asking for administrator rights to run " + string.Join(", ", jobs.Select(j => Path.GetFileName(j.job.File))));
            var p = Runner.Start(jobs.Select(j => j.job).ToList(), status, Sandbox);
            if (p == null)
            {
                foreach (var (a, j) in jobs) { Fail(a, L.Get("err.declined")); TryDelete(Path.GetDirectoryName(j.File)); }
                TryDeleteFile(status);
                return;
            }
            foreach (var (a, _) in jobs) a.Phase = Phase.Waiting;
            var seen = new HashSet<string>();
            void Read()
            {
                string[] lines;
                try { lines = File.ReadAllLines(status); } catch { return; }
                foreach (var line in lines.Where(l => l.Length > 0 && seen.Add(l)))
                {
                    var parts = line.Split(' ');
                    if (parts.Length < 2 || !int.TryParse(parts[1], out int i) || i < 0 || i >= jobs.Count) continue;
                    var a = jobs[i].app;
                    if (parts[0] == "start") a.Phase = Phase.Installing;
                    else if (parts[0] == "done" && parts.Length > 2) Finish(a, int.TryParse(parts[2], out int code) ? code : 1);
                }
            }
            while (!p.HasExited) { Read(); await Task.Delay(250); }
            Read();
            Log.Write("install: runner exit " + p.ExitCode);
            // Anything the runner never reported (it crashed): failed.
            foreach (var (a, _) in jobs.Where(j => j.app.Busy)) Finish(a, 1);
            foreach (var (_, j) in jobs) TryDelete(Path.GetDirectoryName(j.File));
            TryDeleteFile(status);
            p.Dispose();
        }

        void Finish(AppItem a, int code)
        {
            Log.Write("install: " + a.Name + " exit " + code);
            a.Installed = InstalledInfo.Find(a.C.Id);
            a.Progress = 0;
            // the setup window exits with 0 also when it is closed without installing: then nothing was installed
            if (code == 0 && !a.WasInstalled && a.Installed == null) code = 2;
            a.MessageIsError = code != 0 && code != 2;
            a.Message = code == 0 ? (a.WasInstalled ? L.F("done.updated", a.Release?.Version) : L.Get("done.installed"))
                : code == 2 ? L.Get("done.cancelled") : L.F("err.failed", code);   // 2: closed / cancelled in the setup window
            a.Phase = Phase.None;
            var again = a.RunningBefore; a.RunningBefore = null;
            if (code == 0 && again != null && again.Count > 0) { var dir = a.Installed?.Dir; Relaunching = Task.Run(() => { Thread.Sleep(800); Restart.Relaunch(again, dir); }); }
            RaiseCounts();
        }

        /// <summary>The last "open the updated app again" (tests wait for it).</summary>
        public Task Relaunching = Task.CompletedTask;

        void Fail(AppItem a, string text)
        {
            a.Progress = 0; a.MessageIsError = true; a.Message = text; a.Phase = Phase.None;
            RaiseCounts();
        }

        void Tick()
        {
            // Installing: there is no progress from a silent setup, so the bar creeps toward the end.
            foreach (var a in Apps.Where(x => x.Phase == Phase.Installing)) a.Progress = a.Progress + (0.97 - a.Progress) * 0.012;
            var now = DateTime.UtcNow;
            if ((now - lastConflictCheck).TotalSeconds > 3)
            {
                CheckConflicts();
                if (now < watchUninstallUntil) RefreshInstalled();
            }
        }

        static void TryDelete(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
        static void TryDeleteFile(string f) { try { File.Delete(f); } catch { } }

        // ---------------- The Hub's own update ----------------

        SelfUpdate.Found hubUpdate; bool hubUpdating;
        public bool HasHubUpdate => hubUpdate != null;
        public string HubUpdateText => hubUpdating ? L.Get("hubUpdating") : hubUpdate == null ? "" : L.F("hubUpdate", hubUpdate.Version);

        void ApplyHubUpdate()
        {
            if (IsBusy) { ShowNotice(L.Get("closeBusy")); return; }
            hubUpdating = true; RaiseAll();
            var f = hubUpdate;
            Task.Run(() =>
            {
                bool ok = SelfUpdate.Apply(f);
                Ui(() =>
                {
                    hubUpdating = false; RaiseAll();
                    if (ok) { (Application.Current.MainWindow as MainWindow)?.ExitForUpdate(); Application.Current.Shutdown(); } else ShowNotice(L.Get("err.hub"));
                });
            });
        }

        // ---------------- Notice (a short message at the bottom of the window) ----------------

        string notice; DispatcherTimer noticeTimer;
        public string Notice { get => notice; set { notice = value; Raise(nameof(Notice)); Raise(nameof(HasNotice)); } }
        public bool HasNotice => !string.IsNullOrEmpty(notice);
        public void ShowNotice(string text)
        {
            Notice = text;
            noticeTimer?.Stop();
            noticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            noticeTimer.Tick += (s, e) => { noticeTimer.Stop(); Notice = null; };
            noticeTimer.Start();
        }

        // ---------------- Page state, texts ----------------

        AppItem selected;
        public AppItem Selected { get => selected; set { selected = value; Lightbox = -1; Raise(nameof(Selected)); } }

        bool whatsNewTab; int lightbox = -1;
        /// <summary>Right column tab: Features (false) or What's new (true).</summary>
        public bool WhatsNewTab { get => whatsNewTab; set { whatsNewTab = value; Raise(nameof(WhatsNewTab)); } }
        /// <summary>Index of the screenshot shown large, or -1.</summary>
        public int Lightbox { get => lightbox; set { lightbox = value; Raise(nameof(Lightbox)); Raise(nameof(LightboxOpen)); Raise(nameof(LightboxItem)); Raise(nameof(LightboxCounter)); } }
        public bool LightboxOpen => lightbox >= 0 && selected != null && lightbox < selected.Screens.Count;
        public Screenshot LightboxItem => LightboxOpen ? selected.Screens[lightbox] : null;
        public string LightboxCounter => LightboxOpen ? (lightbox + 1) + " / " + selected.Screens.Count : "";

        public string InstallAllText => L.Get("installAll");
        public string UpdateAllText => L.F("updateAll", Apps.Count(a => a.HasUpdate));
        public bool HasUpdates => Apps.Any(a => a.HasUpdate);
        public bool CanInstallAll => Apps.Any(a => a.State == AppState.NotInstalled && a.Release != null);
        public string AppsTitle => L.Get("apps");
        public string LangText => L.Lang == "tr" ? "EN" : "TR";
        public string T_Minimize => L.Get("minimize");
        public string T_Settings => L.Get("settings");
        public string T_CheckAll => L.Get("tray.check");
        public Command CheckAllCommand => checkAllCommand ?? (checkAllCommand = new Command(_ => { CheckAll(); ShowNotice(L.Get("checkingNow")); }, () => !checking));
        Command checkAllCommand;
        public string T_Close => L.Get("close");
        public string Summary
        {
            get
            {
                int n = Apps.Count, inst = Apps.Count(a => a.IsInstalled), up = Apps.Count(a => a.HasUpdate);
                string s = inst == 0 ? L.F("summaryNone", n) : up == 0 ? L.F("summary0", n, inst) : up == 1 ? L.F("summary1", n, inst) : L.F("summary", n, inst, up);
                return s + (checking ? L.Get("checking") : offline ? L.Get("offline") : "");
            }
        }

        public Command InstallAllCommand { get; }
        public Command UpdateAllCommand { get; }
        public Command LangCommand { get; }
        public Command HubUpdateCommand { get; }
    }
}

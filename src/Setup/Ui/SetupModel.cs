using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Creaps.Setup.Engine;

namespace Creaps.Setup.Ui
{
    public enum Screen { Welcome, Progress, Done, Error, UninstallConfirm }
    public abstract class Notify : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Raise([CallerMemberName] string n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
        protected void RaiseAll() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        protected bool Set<T>(ref T field, T value, [CallerMemberName] string n = null)
        {
            if (Equals(field, value)) return false;
            field = value; Raise(n); return true;
        }
    }

    public sealed class Command : ICommand
    {
        readonly Action run; readonly Func<bool> can;
        public Command(Action run, Func<bool> can = null) { this.run = run; this.can = can; }
        public event EventHandler CanExecuteChanged { add { CommandManager.RequerySuggested += value; } remove { CommandManager.RequerySuggested -= value; } }
        public bool CanExecute(object p) => can == null || can();
        public void Execute(object p) => run();
    }

    /// <summary>Creaps colors (Painter's dark theme) for anything the shared styles bind to.</summary>
    public abstract class Themed : Notify
    {
        public Brush AccentBrush { get; } = Gradient();
        public Brush AccentGradient => AccentBrush;
        public Brush FlameFill => AccentBrush;
        public SolidColorBrush AccentTextBrush { get; } = Solid("#9AAEFF");
        public SolidColorBrush OnAccentBrush { get; } = Solid("#FFFFFF");
        public double GlowOpacity => 0.55;
        public bool ButtonGlow => true;

        /// <summary>The Creaps accent: #6E8DFF → #A06BFF at 35°.</summary>
        static Brush Gradient() { var g = new LinearGradientBrush(C("#6E8DFF"), C("#A06BFF"), 35); g.Freeze(); return g; }
        static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
        static SolidColorBrush Solid(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
    }

    /// <summary>Everything the installer window shows.</summary>
    public sealed class SetupModel : Themed
    {
        public readonly Package Pkg;
        public readonly Env Env;
        public bool Uninstall { get; }
        public readonly string UninstallDir;
        readonly ExistingInstall existing;
        CancellationTokenSource cts;

        public Manifest M => Pkg.Manifest;

        public SetupModel(Package pkg, Env env, bool uninstall, string uninstallDir)
        {
            Pkg = pkg; Env = env; Uninstall = uninstall; UninstallDir = uninstallDir;
            existing = uninstall ? null : Installer.FindExisting(env, pkg.Manifest);
            // An older per-user install (0.0.1) counts as installed too: the welcome screen offers "Update".
            var legacy = uninstall || existing != null ? null : Installer.FindLegacy(env, pkg.Manifest);
            installDir = Installer.DefaultDir(env, M, existing, legacy);
            desktopShortcut = Installer.DefaultDesktopShortcut(existing ?? legacy);
            if (existing == null && legacy != null) { existing = legacy; existingIsLegacy = true; }
            AppIcon = LoadIcon(pkg.Icon);
            screen = uninstall ? Screen.UninstallConfirm : Screen.Welcome;
            Loc.I.LanguageChanged += RaiseAll;

            InstallCommand = new Command(() => StartInstall());
            UninstallCommand = new Command(() => StartUninstall());
            OpenCommand = new Command(OpenApp);
            CloseCommand = new Command(() => RequestClose?.Invoke());
            ChangeDirCommand = new Command(ChangeDir, () => CanChangeDir);
            LanguageCommand = new Command(() => Loc.SetLanguage(Loc.Lang == "tr" ? "en" : "tr"));
            SetEnglishCommand = new Command(() => Loc.SetLanguage("en"));
            SetTurkishCommand = new Command(() => Loc.SetLanguage("tr"));
            RetryCommand = new Command(() => { if (Uninstall) StartUninstall(); else StartInstall(); });
            CopyDetailsCommand = new Command(CopyDetails);
        }

        public event Action RequestClose;

        // ---- commands
        public ICommand InstallCommand { get; }
        public ICommand UninstallCommand { get; }
        public ICommand OpenCommand { get; }
        public ICommand CloseCommand { get; }
        public ICommand ChangeDirCommand { get; }
        public ICommand LanguageCommand { get; }
        public ICommand SetEnglishCommand { get; }
        public ICommand SetTurkishCommand { get; }
        public ICommand RetryCommand { get; }

        // ---- app identity
        public string AppName => M.Name;
        public string Description => M.Text(M.Description, Loc.Lang);
        public ImageSource AppIcon { get; }
        public string VersionText => Loc.F("meta.version", M.Version);
        public string SizeText => Loc.Size(Pkg.AppBytes);
        /// <summary>"Version 0.0.2 · 29 MB", or "Version 0.0.1 → 0.0.2 · 29 MB" when another version is installed.</summary>
        public string MetaText => (existing != null && !string.IsNullOrEmpty(existing.Version) && existing.Version != M.Version
            ? Loc.F("meta.change", existing.Version, M.Version) : VersionText) + "  ·  " + SizeText;
        public string WindowTitle => Uninstall ? Loc.F("window.uninstall", M.Name) : Loc.F("window.setup", M.Name);
        public string LanguageName => Loc.T("language.name");
        public bool IsEnglish => Loc.Lang == "en";
        public bool IsTurkish => Loc.Lang == "tr";


        internal static ImageSource LoadIcon(byte[] ico)
        {
            if (ico == null) return null;
            try
            {
                var dec = BitmapDecoder.Create(new MemoryStream(ico), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                var best = dec.Frames.OrderByDescending(f => f.PixelWidth).ThenByDescending(f => f.Format.BitsPerPixel).First();
                best.Freeze();
                return best;
            }
            catch { return null; }
        }

        // ---- welcome
        string installDir;
        bool desktopShortcut;
        public string InstallDir { get => installDir; set { if (Set(ref installDir, value)) Raise(nameof(InstallDirDisplay)); } }
        public string InstallDirDisplay => PathTrim.Fit(installDir, 300, 12);
        bool existingIsLegacy;
        /// <summary>The folder can be changed for a new install, and when moving off an old per-user install.</summary>
        public bool CanChangeDir => existing == null || existingIsLegacy;
        public bool DesktopShortcut { get => desktopShortcut; set => Set(ref desktopShortcut, value); }

        public string InstallButtonText
        {
            get
            {
                if (existing == null) return Loc.T("welcome.install");
                int cmp = CompareVersions(existing.Version, M.Version);
                return Loc.T(cmp < 0 ? "welcome.update" : cmp == 0 ? "welcome.reinstall" : "welcome.downgrade");
            }
        }

        public string ExistingText => existing == null || string.IsNullOrEmpty(existing.Version) ? null : Loc.F("welcome.installed", existing.Version);
        public bool HasExisting => existing != null;

        /// <summary>A conflicting program (e.g. Kopru.exe, the legacy process name of Bridge's predecessor) is running: shown as a warning, never closed.</summary>
        public string ConflictText
        {
            get
            {
                if (M.Conflicts == null) return null;
                foreach (var c in M.Conflicts)
                    if (Processes.IsRunning(c.Process)) return M.Text(c.Message, Loc.Lang);
                return null;
            }
        }

        static int CompareVersions(string a, string b)
        {
            Version va, vb;
            if (Version.TryParse(a, out va) && Version.TryParse(b, out vb)) return va.CompareTo(vb);
            return string.CompareOrdinal(a, b);
        }

        void ChangeDir()
        {
            var owner = Application.Current.MainWindow;
            var picked = FolderPicker.Pick(owner, Path.GetDirectoryName(InstallDir), M.Name);
            if (picked == null) return;
            if (!Path.GetFileName(picked.TrimEnd('\\')).Equals(M.Name, StringComparison.OrdinalIgnoreCase)) picked = Path.Combine(picked, M.Name);
            InstallDir = picked;
        }

        // ---- screens
        Screen screen;
        public Screen Screen { get => screen; set { if (Set(ref screen, value)) { Raise(nameof(IsBusy)); Raise(nameof(ShowOpen)); ScreenChanged?.Invoke(value); } } }
        public bool ShowOpen => screen == Screen.Done && !Uninstall;
        public event Action<Screen> ScreenChanged;
        public bool IsBusy => screen == Screen.Progress;

        // ---- progress
        double progressTarget, progressShown;
        string stepText = "";
        public double ProgressTarget { get => progressTarget; set => Set(ref progressTarget, value); }
        /// <summary>Smoothed progress for the flame, the bar and the percentage (driven by the window every frame).</summary>
        public double Progress { get => progressShown; set { if (Set(ref progressShown, value)) { Raise(nameof(PercentText)); Raise(nameof(FlameLevel)); } } }
        /// <summary>How full the flame is: fills while installing, drains while uninstalling.</summary>
        public double FlameLevel => Uninstall ? 1 - progressShown : progressShown;
        public string PercentText => ((int)Math.Floor(progressShown * 100 + 0.0001)).ToString(Loc.Culture) + "%";
        public string StepText { get => stepText; set => Set(ref stepText, value); }
        public string ProgressTitle => Loc.F(Uninstall ? "progress.title_uninstall" : HasExisting ? "progress.title_update" : "progress.title", M.Name);
        public bool Draining => Uninstall;

        // ---- done / error
        public string DoneTitle => Loc.F(Uninstall ? "done.title_uninstall" : "done.title", M.Name);
        public string DoneSubtitle => Uninstall ? Loc.T("done.subtitle_uninstall") : Loc.T("done.subtitle");
        public string OpenText => Loc.F("done.open", M.Name);
        string errorText, errorDetails, copyText;
        bool canRetry = true;
        public string ErrorText { get => errorText; set => Set(ref errorText, value); }
        public bool CanRetry { get => canRetry; set => Set(ref canRetry, value); }
        public string CopyText => copyText ?? Loc.T("error.copy");
        public ICommand CopyDetailsCommand { get; private set; }

        /// <summary>Shows the branded error screen. Never a Windows message box.</summary>
        public void ShowError(Exception e, bool canRetry = true)
        {
            var root = Unwrap(e);
            ErrorText = root is SetupException ? root.Message : Loc.T("error.unexpected");
            errorDetails = M.Name + " " + M.Version + " setup (" + (Uninstall ? "uninstall" : "install") + ")\r\n"
                         + "Windows " + Environment.OSVersion.Version + ", " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n"
                         + "Log: " + Log.File + "\r\n\r\n" + (root.InnerException ?? root) + (root.InnerException != null ? "\r\n\r\n" + root.Message : "");
            CanRetry = canRetry;
            copyText = null; Raise(nameof(CopyText));
            Log.Write("ui: error screen: " + root);
            Screen = Screen.Error;
        }

        /// <summary>Strips Task/aggregate wrappers but keeps our own SetupException (its message is the user-facing one).</summary>
        public static Exception Unwrap(Exception e)
        {
            while (e is AggregateException ae && ae.InnerExceptions.Count == 1) e = ae.InnerExceptions[0];
            while (e is System.Reflection.TargetInvocationException && e.InnerException != null) e = e.InnerException;
            return e;
        }

        void CopyDetails()
        {
            try { Clipboard.SetText(errorDetails ?? ErrorText ?? ""); copyText = Loc.T("error.copied"); }
            catch (Exception e) { Log.Write("ui: copy failed: " + e.Message); }
            Raise(nameof(CopyText));
        }
        public string ErrorTitle => Loc.T(Uninstall ? "error.title_uninstall" : "error.title");

        // ---- uninstall
        bool deleteData;
        public bool DeleteData { get => deleteData; set => Set(ref deleteData, value); }
        public string UninstallTitle => Loc.F("uninstall.title", M.Name);
        public string UninstallSubtitle => Loc.F("uninstall.subtitle", M.Name);
        public string DataFoldersText => string.Join("\n", (M.DataFolders ?? new System.Collections.Generic.List<string>()).Select(d => PathTrim.Fit(Env.ExpandFolder(d), 290, 11.5)));
        public bool HasDataFolders => M.DataFolders != null && M.DataFolders.Count > 0;

        // ---- actions
        public bool InstallSucceeded { get; private set; }
        string installedDir;

        public Task StartInstall(string failAt = null)
        {
            var dir = InstallDir;
            var opts = new InstallOptions { Dir = dir, DesktopShortcut = DesktopShortcut, FailAt = failAt };
            return Run(ct => new Installer(Pkg, Env).Run(opts, Report, ct), () => { installedDir = dir; InstallSucceeded = true; });
        }

        public Task StartUninstall()
        {
            bool data = DeleteData;
            return Run(ct => new Uninstaller(Pkg, Env).Run(UninstallDir, data, Report, ct), () => InstallSucceeded = true);
        }

        Task Run(Action<CancellationToken> work, Action onDone)
        {
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            ProgressTarget = 0; Progress = 0;
            StepText = Loc.T("progress.preparing");
            Screen = Screen.Progress;
            var ui = SynchronizationContext.Current;
            return Task.Run(() =>
            {
                // A short beat so the screen change is visible even for tiny apps.
                Thread.Sleep(350);
                work(ct);
            }, ct).ContinueWith(t =>
            {
                if (t.Exception != null)
                {
                    var e = Unwrap(t.Exception);
                    if (e is OperationCanceledException) { Screen = Uninstall ? Screen.UninstallConfirm : Screen.Welcome; return; }
                    ShowError(e);
                }
                else if (t.IsCanceled) { Screen = Uninstall ? Screen.UninstallConfirm : Screen.Welcome; }
                else
                {
                    ProgressTarget = 1;
                    onDone();
                    DoneAfterFill();
                }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        async void DoneAfterFill()
        {
            // Let the flame finish filling before the done screen.
            for (int i = 0; i < 60 && Progress < 0.995; i++) await Task.Delay(16);
            await Task.Delay(260);
            Screen = Screen.Done;
            Done?.Invoke();
        }

        public event Action Done;

        void Report(double f, string status)
        {
            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                ProgressTarget = Math.Max(ProgressTarget, Math.Min(1, f));
                if (!string.IsNullOrEmpty(status)) StepText = status;
            }));
        }

        public void Cancel() => cts?.Cancel();

        void OpenApp()
        {
            try
            {
                var exe = Path.Combine(installedDir ?? InstallDir, M.Exe);
                // As the normal user, not with the installer's administrator rights.
                UserLaunch.Start(exe, null, Env);
                Log.Write("ui: opened " + exe);
            }
            catch (Exception e) { Log.Write("ui: open failed: " + e.Message); }
            RequestClose?.Invoke();
        }

        /// <summary>Called by the window every frame: eases the shown progress toward the engine's value.</summary>
        public void Tick(double dt)
        {
            double target = ProgressTarget;
            double d = target - progressShown;
            if (Math.Abs(d) < 0.0005) { if (progressShown != target) Progress = target; return; }
            Progress = progressShown + d * Math.Min(1, dt * 7);
        }
    }
}

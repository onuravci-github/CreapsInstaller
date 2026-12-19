using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Creaps.Setup.Engine;

namespace Creaps.Setup.Ui
{
    public enum UpdateState { Working, Error, Done }

    /// <summary>The small update window: started by the app via "CreapsSetup.exe --update".</summary>
    public sealed class UpdateModel : Themed
    {
        readonly Package pkg;
        readonly Env env;
        readonly string dir, repo, version;
        readonly bool relaunch;
        CancellationTokenSource cts;

        public UpdateModel(Package pkg, Env env, string dir, string repo, string version, bool relaunch)
        {
            this.pkg = pkg; this.env = env; this.dir = dir; this.repo = repo; this.version = version; this.relaunch = relaunch;
            AppIcon = SetupModel.LoadIcon(pkg.Icon);
            CancelCommand = new Command(() => cts?.Cancel(), () => CanCancel);
            RetryCommand = new Command(() => Start());
            CloseCommand = new Command(() => RequestClose?.Invoke());
            CopyDetailsCommand = new Command(CopyDetails);
            Loc.I.LanguageChanged += RaiseAll;
        }

        public event Action RequestClose;
        public ICommand CancelCommand { get; }
        public ICommand RetryCommand { get; }
        public ICommand CloseCommand { get; }
        public ICommand CopyDetailsCommand { get; }

        public string AppName => pkg.Manifest.Name;
        public ImageSource AppIcon { get; }
        public string WindowTitle => Loc.F("update.title", AppName);

        UpdateState state;
        public UpdateState State { get => state; set { if (Set(ref state, value)) { Raise(nameof(Title)); Raise(nameof(Subtitle)); Raise(nameof(IsWorking)); Raise(nameof(IsError)); } } }
        public bool IsWorking => state == UpdateState.Working;
        public bool IsError => state == UpdateState.Error;

        public string Title => state == UpdateState.Error ? Loc.T("error.update_title")
                             : state == UpdateState.Done ? Loc.F("update.ready", AppName, version)
                             : Loc.F("update.title", AppName);
        public string Subtitle => state == UpdateState.Error ? errorText : Loc.F("update.versions", pkg.Manifest.Version, version);

        string step = "", errorText, details, copyText;
        double target, shown;
        bool canCancel = true;
        public string StepText { get => step; set => Set(ref step, value); }
        public double Progress { get => shown; set { if (Set(ref shown, value)) Raise(nameof(PercentText)); } }
        public double ProgressTarget { get => target; set => target = value; }
        public string PercentText => ((int)Math.Floor(shown * 100 + 0.0001)).ToString(Loc.Culture) + "%";
        public bool CanCancel { get => canCancel; set { if (Set(ref canCancel, value)) CommandManager.InvalidateRequerySuggested(); } }
        public string CopyText => copyText ?? Loc.T("error.copy");
        public bool Succeeded { get; private set; }

        public void Tick(double dt)
        {
            double d = target - shown;
            if (Math.Abs(d) < 0.0005) { if (shown != target) Progress = target; return; }
            Progress = shown + d * Math.Min(1, dt * 7);
        }

        public Task Start()
        {
            cts = new CancellationTokenSource();
            var ct = cts.Token;
            target = 0; Progress = 0; CanCancel = true;
            StepText = Loc.T("update.checking");
            State = UpdateState.Working;
            return Task.Run(() => Updater.Run(pkg, env, dir, repo, version, Report, ct), ct).ContinueWith(t =>
            {
                if (t.Exception != null || t.IsCanceled)
                {
                    var e = t.Exception != null ? SetupModel.Unwrap(t.Exception) : new OperationCanceledException();
                    if (e is OperationCanceledException) { Log.Write("update: cancelled"); RequestClose?.Invoke(); return; }
                    ShowError(e);
                    return;
                }
                target = 1;
                Succeeded = true;
                State = UpdateState.Done;
                Finish();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        async void Finish()
        {
            await Task.Delay(1100);
            if (relaunch) StartApp();
            RequestClose?.Invoke();
        }

        void StartApp()
        {
            try
            {
                var exe = Path.Combine(dir, pkg.Manifest.Exe);
                var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = dir };
                if (env.IsSandbox) psi.EnvironmentVariables["CREAPS_DATA_DIR"] = env.SandboxEnvDataDir;
                Process.Start(psi)?.Dispose();
                Log.Write("update: relaunched " + exe);
            }
            catch (Exception e) { Log.Write("update: relaunch failed: " + e.Message); }
        }

        public void ShowError(Exception e)
        {
            e = SetupModel.Unwrap(e);
            errorText = e is SetupException ? e.Message : Loc.T("error.unexpected");
            details = AppName + " update " + pkg.Manifest.Version + " -> " + version + " (" + repo + ")\r\nLog: " + Log.File + "\r\n\r\n" + (e.InnerException ?? e);
            copyText = null; Raise(nameof(CopyText));
            Log.Write("update: error screen: " + e);
            State = UpdateState.Error;
            Raise(nameof(Subtitle));
        }

        void CopyDetails()
        {
            try { Clipboard.SetText(details ?? ""); copyText = Loc.T("error.copied"); } catch { }
            Raise(nameof(CopyText));
        }

        void Report(double f, string text)
        {
            Application.Current.Dispatcher.BeginInvoke(new Action(() =>
            {
                target = Math.Max(target, Math.Min(1, f));
                if (!string.IsNullOrEmpty(text)) StepText = text;
                // Once the install itself starts, it finishes or rolls back on its own.
                if (f >= 0.6) CanCancel = false;
            }));
        }

        public bool IsBusy => state == UpdateState.Working;

        /// <summary>Screenshots only: freeze a state.</summary>
        internal void Fake(UpdateState s, double p, string text, string error)
        {
            target = p; Progress = p; StepText = text ?? StepText;
            if (s == UpdateState.Error) ShowError(new SetupException(error)); else State = s;
        }
    }
}

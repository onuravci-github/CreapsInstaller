using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Creaps.Hub
{
    /// <summary>The Windows side of the Hub: opening and removing apps, running the setups, replacing the Hub's own exe.
    /// (The Mac side is Mac\HubModel.Mac.cs.)</summary>
    public sealed partial class HubModel
    {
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

        // ---------------- Setups ----------------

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

        // ---------------- The Hub's own update ----------------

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
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace Creaps.Setup.Engine
{
    /// <summary>Removes the app: files, shortcuts, uninstall entry, the manifest's registry keys and Run values; user data only on request.</summary>
    public sealed class Uninstaller
    {
        readonly Package pkg;
        readonly Env env;
        Manifest M => pkg.Manifest;

        public Uninstaller(Package pkg, Env env) { this.pkg = pkg; this.env = env; }


        /// <summary>The user's data folders that exist right now.</summary>
        public string[] ExistingDataFolders() =>
            (M.DataFolders ?? new System.Collections.Generic.List<string>()).Select(env.ExpandFolder).Where(Directory.Exists).ToArray();

        public void Run(string dir, bool deleteData, Action<double, string> report, CancellationToken ct)
        {
            dir = Path.GetFullPath(dir).TrimEnd('\\');
            Log.Write("uninstall: " + M.Id + " from " + dir + (deleteData ? " (and user data)" : "") + (env.IsSandbox ? " (sandbox " + env.Sandbox + ")" : ""));
            var exe = Path.Combine(dir, M.Exe);

            if (!string.IsNullOrEmpty(M.BeforeUninstall) && File.Exists(exe))
            {
                report(0.05, Loc.F("progress.unregister", M.Name));
                if (env.IsSandbox) Log.Write("uninstall: sandbox, skipped " + M.Exe + " " + M.BeforeUninstall);
                else Installer.RunExe(exe, M.BeforeUninstall, dir);
            }

            report(0.1, Loc.F("progress.closing", M.Name));
            if (Directory.Exists(dir) && !Processes.CloseApp(M, dir, env, ct)) throw new SetupException(Loc.F("error.close", M.Name));

            // Shortcuts (only ones that point into the install folder, or our own Start menu entry).
            report(0.25, Loc.T("progress.remove_shortcuts"));
            var start = Path.Combine(env.StartMenuDir, M.Name + ".lnk");
            var desk = Path.Combine(env.DesktopDir, M.Name + ".lnk");
            foreach (var lnk in new[] { start, desk })
                if (File.Exists(lnk) && (Installer.PointsInto(lnk, dir) || Shortcut.TargetOf(lnk) == null)) Installer.TryDeleteFile(lnk);

            // Registry: Run values, the app's own keys, the uninstall entry.
            report(0.35, Loc.T("progress.remove_registry"));
            if (M.RunValues != null && M.RunValues.Count > 0)
                using (var run = env.UserHive.OpenSubKey(env.RunKey, true))
                    if (run != null)
                        foreach (var v in M.RunValues)
                            if (run.GetValue(v) != null) { run.DeleteValue(v, false); Log.Write("uninstall: removed Run value " + v); }
            if (M.RegistryValues != null)
                foreach (var rv in M.RegistryValues)
                    using (var k = env.UserHive.OpenSubKey(env.MapUserKey(rv.Key), true))
                        if (k != null && k.GetValue(rv.Name) != null) { k.DeleteValue(rv.Name, false); Log.Write("uninstall: removed value " + rv.Key + " | " + rv.Name); }
            if (M.RegistryKeys != null)
                foreach (var key in M.RegistryKeys) { Env.DeleteKeyTree(env.MapUserKey(key), env.UserHive); Log.Write("uninstall: removed key " + key); }
            Env.DeleteKeyTree(env.UninstallKey(M.Id), env.UninstallHive);

            // Files
            report(0.5, Loc.T("progress.remove_files"));
            if (Directory.Exists(dir))
            {
                var files = pkg.InstalledFiles ?? new System.Collections.Generic.List<string>();
                int i = 0;
                foreach (var r in files)
                {
                    var f = Path.Combine(dir, r);
                    if (Path.GetFullPath(f).StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase)) DeleteWithRetry(f, dir);
                    if (++i % 20 == 0) report(0.5 + 0.3 * i / Math.Max(1, files.Count), Loc.T("progress.remove_files"));
                }
                // The folder is the app's own (…\<Name>): whatever the app left there goes too.
                if (IsOwnFolder(dir)) Installer.TryDelete(dir);
                else Installer.RemoveEmptyDirs(dir);
                if (Directory.Exists(dir)) Log.Write("uninstall: could not remove " + dir);
            }
            // Leftovers of earlier updates (".<Name>.old-*"), then the empty "Creaps" parent folder.
            Installer.CleanLeftovers(Path.GetDirectoryName(dir), M.Name);
            try
            {
                var parent = Path.GetDirectoryName(dir);
                if (parent != null && Path.GetFileName(parent).Equals("Creaps", StringComparison.OrdinalIgnoreCase) && !Directory.EnumerateFileSystemEntries(parent).Any())
                    Directory.Delete(parent);
            }
            catch { }

            if (deleteData)
            {
                report(0.85, Loc.T("progress.remove_data"));
                foreach (var d in ExistingDataFolders())
                {
                    if (!IsSafeDataFolder(d)) { Log.Write("uninstall: refused to delete data folder " + d); continue; }
                    Installer.TryDelete(d);
                    Log.Write("uninstall: deleted data " + d);
                    // Remove "...\Creaps" if that was the last app in it.
                    try
                    {
                        var p = Path.GetDirectoryName(d);
                        if (Path.GetFileName(p).Equals("Creaps", StringComparison.OrdinalIgnoreCase) && !Directory.EnumerateFileSystemEntries(p).Any()) Directory.Delete(p);
                    }
                    catch { }
                }
            }
            env.PruneEmptySandboxKeys();
            report(1, Loc.T("progress.finishing"));
            Log.Write("uninstall: done");
        }

        bool IsOwnFolder(string dir) =>
            Path.GetFileName(dir).Equals(M.Name, StringComparison.OrdinalIgnoreCase) && dir.Split('\\').Length >= 3;

        /// <summary>Never delete a top-level or shared folder, whatever a manifest says.</summary>
        bool IsSafeDataFolder(string d)
        {
            d = d.TrimEnd('\\');
            var forbidden = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                env.User.Roaming, env.User.Local,
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                env.Sandbox ?? "",
            };
            if (forbidden.Any(f => f.Length > 0 && (d.Equals(f.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) || f.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase)))) return false;
            if (Path.GetFileName(d).Equals("Creaps", StringComparison.OrdinalIgnoreCase)) return false;
            return d.Split('\\').Length >= 4;
        }

        void DeleteWithRetry(string f, string dir)
        {
            for (int i = 0; i < 10; i++)
            {
                try { if (File.Exists(f)) { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } return; }
                catch (Exception e)
                {
                    // The CreapsSetup.exe that started us still runs (it waits for a silent uninstall). A running exe can be
                    // renamed: move it out to a uniquely named folder, removed after exit. The install folder itself is
                    // never deleted later, because a new install may already be using it by then.
                    if (Path.GetFileName(f).Equals(Installer.SetupExeName, StringComparison.OrdinalIgnoreCase))
                    {
                        try
                        {
                            var hold = Path.Combine(Path.GetDirectoryName(dir), "." + M.Name + ".old-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                            Directory.CreateDirectory(hold);
                            File.Move(f, Path.Combine(hold, Installer.SetupExeName));
                            Installer.DeleteNowOrAfterExit(hold);
                            return;
                        }
                        catch (Exception m) { Log.Write("uninstall: could not move the running " + f + ": " + m.Message); }
                    }
                    if (i == 9) Log.Write("uninstall: could not delete " + f + ": " + e.Message);
                    Thread.Sleep(200);
                }
            }
        }

        /// <summary>
        /// Deletes this exe (and its temp folder) a moment after the process exits, plus ".old-*" folders that were still
        /// in use (held by the CreapsSetup.exe that waits for us). Two passes,
        /// a few seconds apart, so a parent that exits a little later is covered too.
        /// </summary>
        public static void ScheduleCleanup(bool deleteSelf)
        {
            var exe = Process.GetCurrentProcess().MainModule.FileName;
            var folder = Path.GetDirectoryName(exe);
            bool ownTemp = Path.GetFileName(folder).StartsWith("Creaps-Uninstall-", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(folder).StartsWith("Creaps-Update-", StringComparison.OrdinalIgnoreCase);
            // Only uniquely named folders (".<Name>.old-<guid>", ".new-<guid>") are ever deleted after exit.
            var dirs = new System.Collections.Generic.List<string>();
            lock (Installer.PendingDeletes) dirs.AddRange(Installer.PendingDeletes);
            var pass = new StringBuilder();
            foreach (var d in dirs)
            {
                pass.Append(" & rmdir /s /q ").Append(Installer.Quote(d)).Append(" 2> nul");
                var parent = Path.GetDirectoryName(d);
                if (Path.GetFileName(parent).Equals("Creaps", StringComparison.OrdinalIgnoreCase)) pass.Append(" & rmdir ").Append(Installer.Quote(parent)).Append(" 2> nul");
            }
            if (!deleteSelf && dirs.Count == 0) return;
            string cmd = "/c ping 127.0.0.1 -n 3 > nul"
                       + (deleteSelf ? " & del /f /q " + Installer.Quote(exe) + (ownTemp ? " & rmdir /s /q " + Installer.Quote(folder) : "") : "") + pass;
            if (dirs.Count > 0) cmd += " & ping 127.0.0.1 -n 5 > nul" + pass;
            Log.Write("cleanup after exit: cmd " + cmd);
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), cmd)
            {
                CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetTempPath()
            })?.Dispose();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace Creaps.Setup.Engine
{
    public sealed class InstallOptions
    {
        public string Dir;
        public bool DesktopShortcut;
        /// <summary>Tests only: throw at this point to exercise the rollback ("swap", "register").</summary>
        public string FailAt;
    }

    public sealed class ExistingInstall
    {
        public string Dir;
        public string Version;
        /// <summary>The user's earlier choice: on, and the shortcut is still there (deleted by hand = keep it gone).</summary>
        public bool DesktopShortcut;
    }

    /// <summary>Error the user can act on; the message is already localized.</summary>
    public sealed class SetupException : Exception
    {
        public SetupException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// Installs or upgrades the app: runtime → close the app → unpack next to the target → swap files (old ones kept aside)
    /// → uninstaller, shortcuts, uninstall entry. Any failure after the swap starts puts the previous version back.
    /// </summary>
    public sealed class Installer
    {
        /// <summary>The installer copy kept in the install folder: uninstalls, and applies updates for the app.</summary>
        public const string SetupExeName = "CreapsSetup.exe";
        /// <summary>Small file next to it that tells the app its id, version and update repo (read by UpdateCheck.cs).</summary>
        public const string InfoFileName = "CreapsSetup.json";

        readonly Package pkg;
        readonly Env env;
        Manifest M => pkg.Manifest;

        public Installer(Package pkg, Env env) { this.pkg = pkg; this.env = env; }

        public static ExistingInstall FindExisting(Env env, Manifest m)
        {
            try
            {
                using (var k = env.UninstallHive.OpenSubKey(env.UninstallKey(m.Id)))
                {
                    var dir = k?.GetValue("InstallLocation") as string;
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
                    var lnk = Path.Combine(env.DesktopDir, m.Name + ".lnk");
                    bool chosen = k.GetValue("DesktopShortcut") is int v ? v != 0 : true;
                    return new ExistingInstall
                    {
                        Dir = dir, Version = k.GetValue("DisplayVersion") as string ?? "",
                        DesktopShortcut = chosen && File.Exists(lnk) && PointsInto(lnk, dir),
                    };
                }
            }
            catch { return null; }
        }

        /// <summary>
        /// A per-user install made by Creaps Installer 0.0.1 (%LOCALAPPDATA%\Programs\Creaps\&lt;Name&gt; + HKCU uninstall entry),
        /// which the machine-wide install replaces. Null if there is none.
        /// </summary>
        public static ExistingInstall FindLegacy(Env env, Manifest m)
        {
            try
            {
                string dir = null, version = "";
                using (var k = env.UserHive.OpenSubKey(env.LegacyUninstallKey(m.Id)))
                    if (k != null) { dir = k.GetValue("InstallLocation") as string; version = k.GetValue("DisplayVersion") as string ?? ""; }
                if (string.IsNullOrEmpty(dir)) dir = env.LegacyInstallDir(m.Name);
                bool hasKey = version.Length > 0;
                if (!Directory.Exists(dir) && !hasKey) return null;
                var lnk = Path.Combine(env.LegacyDesktopDir, m.Name + ".lnk");
                return new ExistingInstall { Dir = dir, Version = version, DesktopShortcut = File.Exists(lnk) && PointsInto(lnk, dir) };
            }
            catch { return null; }
        }

        /// <summary>
        /// Where to install by default: the current install's folder; an old per-user install's folder when the user had
        /// chosen it (e.g. D:\Program Files\Tidy); otherwise the machine-wide default (also instead of 0.0.1's default
        /// %LOCALAPPDATA%\Programs\Creaps\&lt;Name&gt;).
        /// </summary>
        public static string DefaultDir(Env env, Manifest m, ExistingInstall existing, ExistingInstall legacy)
        {
            if (existing != null) return existing.Dir;
            if (legacy != null && Directory.Exists(legacy.Dir) && !SamePath(legacy.Dir, env.LegacyInstallDir(m.Name))) return legacy.Dir;
            return env.DefaultInstallDir(m.Name);
        }

        /// <summary>
        /// Removes the old per-user install: HKCU uninstall entry and per-user shortcuts, and its folder unless the new
        /// install went into the same folder. User data is kept.
        /// </summary>
        void RemoveLegacy(ExistingInstall legacy, bool sameFolder)
        {
            Log.Write("migrate: removing the per-user install in " + legacy.Dir + (sameFolder ? " (same folder: only its entry and shortcuts)" : ""));
            foreach (var lnk in new[] { Path.Combine(env.LegacyStartMenuDir, M.Name + ".lnk"), Path.Combine(env.LegacyDesktopDir, M.Name + ".lnk") })
                if (File.Exists(lnk) && PointsInto(lnk, legacy.Dir)) TryDeleteFile(lnk);
            Env.DeleteKeyTree(env.LegacyUninstallKey(M.Id), env.UserHive);
            if (sameFolder) return;
            // Only the app's own folder (…\<Name>) is deleted, whatever the old entry says.
            if (Directory.Exists(legacy.Dir) && Path.GetFileName(legacy.Dir.TrimEnd('\\')).Equals(M.Name, StringComparison.OrdinalIgnoreCase))
            {
                TryDelete(legacy.Dir);
                if (Directory.Exists(legacy.Dir)) Log.Write("migrate: could not remove all of " + legacy.Dir);
            }
            var parent = Path.GetDirectoryName(legacy.Dir.TrimEnd('\\'));
            CleanLeftovers(parent, M.Name);
            try
            {
                if (Path.GetFileName(parent).Equals("Creaps", StringComparison.OrdinalIgnoreCase) && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
                    Directory.Delete(parent);
            }
            catch { }
        }

        public static bool SamePath(string a, string b) =>
            string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        /// <summary>New install: on. Update: whatever the user had (a desktop shortcut they deleted stays deleted).</summary>
        public static bool DefaultDesktopShortcut(ExistingInstall existing) => existing == null || existing.DesktopShortcut;

        public string ShortcutPath => Path.Combine(env.StartMenuDir, M.Name + ".lnk");
        public string DesktopShortcutPath => Path.Combine(env.DesktopDir, M.Name + ".lnk");

        public void Run(InstallOptions o, Action<double, string> report, CancellationToken ct)
        {
            string dir = Path.GetFullPath(o.Dir).TrimEnd('\\');
            string parent = Path.GetDirectoryName(dir) ?? throw new SetupException(Loc.T("error.bad_folder"));
            Log.Write("install: " + M.Id + " " + M.Version + " -> " + dir + (env.IsSandbox ? " (sandbox " + env.Sandbox + ")" : ""));
            Directory.CreateDirectory(parent);
            CleanLeftovers(parent, M.Name);

            // Disk space (files are moved, not copied, so the app's size plus a margin is enough).
            try
            {
                var free = new DriveInfo(Path.GetPathRoot(dir)).AvailableFreeSpace;
                if (free < pkg.AppBytes + 32L * 1024 * 1024)
                    throw new SetupException(Loc.F("error.disk", Loc.Size(pkg.AppBytes + 32L * 1024 * 1024)));
            }
            catch (ArgumentException) { }

            double runtimeShare = 0;
            // 1. Runtime
            if (!Runtime.IsPresent(M.Runtime))
            {
                if (M.Runtime == "netfx472") throw new SetupException(Loc.T("error.netfx"));
                runtimeShare = 0.4;
                report(0, Loc.T("progress.runtime_connect"));
                var file = Runtime.Download(env.TempDir, (got, total) =>
                {
                    double f = total > 0 ? (double)got / total : 0;
                    report(f * runtimeShare * 0.8, total > 0 ? Loc.F("progress.runtime_download", Loc.Size(got), Loc.Size(total)) : Loc.T("progress.runtime_connect"));
                }, ct);
                ct.ThrowIfCancellationRequested();
                report(runtimeShare * 0.8, Loc.T("progress.runtime_install"));
                if (!Runtime.Install(file)) throw new SetupException(Loc.T("error.runtime"));
                report(runtimeShare, Loc.T("progress.runtime_install"));
            }
            Func<double, double> P = f => runtimeShare + f * (1 - runtimeShare);

            // 2. Close the running app (also a copy running from the old per-user install that this one replaces)
            var legacy = FindLegacy(env, M);
            bool legacyHere = legacy != null && SamePath(legacy.Dir, dir);
            foreach (var d in new[] { dir, legacyHere ? null : legacy?.Dir })
            {
                if (d == null || !Directory.Exists(d)) continue;
                report(P(0.01), Loc.F("progress.closing", M.Name));
                if (!Processes.CloseApp(M, d, env, ct)) throw new SetupException(Loc.F("error.close", M.Name));
            }

            string token = Guid.NewGuid().ToString("N").Substring(0, 8);
            string staging = Path.Combine(parent, "." + M.Name + ".new-" + token);
            string backup = Path.Combine(parent, "." + M.Name + ".old-" + token);
            var movedOld = new List<string>();  // relative paths now in backup
            var movedNew = new List<string>();  // relative paths now in dir
            RegistrySnapshot regBefore = null;
            bool hadShortcut = File.Exists(ShortcutPath), hadDesktop = File.Exists(DesktopShortcutPath);
            bool swapStarted = false;

            try
            {
                // 3. Unpack next to the target folder (same drive, so the swap is just renames).
                long total = Math.Max(1, pkg.Files.Sum(e => e.Size));
                var rel = pkg.Files.Select(e => e.Path).ToList();
                var tick = Stopwatch.StartNew();
                pkg.Extract(r => SafeCombine(staging, r), done =>
                {
                    if (tick.ElapsedMilliseconds > 50) { report(P(0.03 + 0.82 * done / total), Loc.T("progress.extract")); tick.Restart(); }
                }, ct);
                rel.Add(SetupExeName);
                rel.Add(InfoFileName);
                pkg.WriteUninstaller(Path.Combine(staging, SetupExeName), rel);
                File.WriteAllText(Path.Combine(staging, InfoFileName), InfoJson(), new System.Text.UTF8Encoding(false));
                report(P(0.86), Loc.T("progress.extract"));

                // 4. Swap: old files aside, new files in.
                ct.ThrowIfCancellationRequested();
                swapStarted = true;
                report(P(0.88), Loc.T("progress.extract"));
                if (Directory.Exists(dir))
                {
                    foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                    {
                        string r = f.Substring(dir.Length + 1);
                        string dst = Path.Combine(backup, r);
                        Directory.CreateDirectory(Path.GetDirectoryName(dst));
                        MoveWithRetry(f, dst, dir, ct);
                        movedOld.Add(r);
                    }
                }
                Directory.CreateDirectory(dir);
                foreach (var r in rel)
                {
                    string dst = Path.Combine(dir, r);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Move(Path.Combine(staging, r), dst);
                    movedNew.Add(r);
                    if (o.FailAt == "swap" && movedNew.Count == Math.Max(1, rel.Count / 2)) throw new IOException("Test failure injected during the swap.");
                }

                // 5. Register: uninstall entry, shortcuts.
                report(P(0.94), Loc.T("progress.shortcuts"));
                regBefore = RegistrySnapshot.Take(env.UninstallHive, env.UninstallKey(M.Id));
                desktopShortcut = o.DesktopShortcut;
                WriteUninstallEntry(dir);
                var exe = Path.Combine(dir, M.Exe);
                var desc = M.Text(M.Description, "en");
                Shortcut.Create(ShortcutPath, exe, dir, desc, M.Id);
                if (o.DesktopShortcut) Shortcut.Create(DesktopShortcutPath, exe, dir, desc, M.Id);
                else if (hadDesktop && PointsInto(DesktopShortcutPath, dir)) File.Delete(DesktopShortcutPath);
                if (o.FailAt == "register") throw new IOException("Test failure injected while registering.");

                if (!string.IsNullOrEmpty(M.AfterInstall))
                {
                    if (env.IsSandbox) Log.Write("install: sandbox, skipped " + M.Exe + " " + M.AfterInstall);
                    else RunExe(exe, M.AfterInstall, dir);
                }
            }
            catch (Exception ex)
            {
                Log.Write("install: FAILED: " + ex);
                if (swapStarted)
                {
                    report(P(0.9), Loc.T("progress.rollback"));
                    Rollback(dir, staging, backup, movedOld, movedNew, regBefore, hadShortcut, hadDesktop);
                }
                TryDelete(staging);
                if (ex is OperationCanceledException || ex is SetupException) throw;
                throw new SetupException(Loc.T(swapStarted && movedOld.Count > 0 ? "error.restored" : "error.unexpected"), ex);
            }

            // 6. Clean up: the previous version is no longer needed.
            report(P(0.98), Loc.T("progress.finishing"));
            DeleteNowOrAfterExit(backup);
            DeleteNowOrAfterExit(staging);
            RemoveEmptyDirs(dir);
            if (legacy != null)
            {
                try { RemoveLegacy(legacy, legacyHere); }
                catch (Exception e) { Log.Write("migrate: " + e); }   // the new install is done; leftovers are only logged
            }
            Log.Write("install: done");
            report(1, Loc.T("progress.finishing"));
        }

        void Rollback(string dir, string staging, string backup, List<string> movedOld, List<string> movedNew, RegistrySnapshot reg, bool hadShortcut, bool hadDesktop)
        {
            Log.Write("rollback: removing " + movedNew.Count + " new files, restoring " + movedOld.Count + " old files");
            foreach (var r in movedNew) { try { File.Delete(Path.Combine(dir, r)); } catch (Exception e) { Log.Write("rollback: " + e.Message); } }
            foreach (var r in movedOld)
            {
                try
                {
                    string dst = Path.Combine(dir, r);
                    Directory.CreateDirectory(Path.GetDirectoryName(dst));
                    File.Move(Path.Combine(backup, r), dst);
                }
                catch (Exception e) { Log.Write("rollback: " + e.Message); }
            }
            if (reg != null) reg.Restore();
            if (!hadShortcut) TryDeleteFile(ShortcutPath);
            if (!hadDesktop) TryDeleteFile(DesktopShortcutPath);
            if (movedOld.Count == 0) TryDelete(dir); else RemoveEmptyDirs(dir);
            DeleteNowOrAfterExit(backup);
            DeleteNowOrAfterExit(staging);
        }

        bool desktopShortcut;

        string InfoJson()
        {
            Func<string, string> q = s => s == null ? "null" : "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
            return "{\n  \"id\": " + q(M.Id) + ",\n  \"name\": " + q(M.Name) + ",\n  \"version\": " + q(M.Version)
                 + ",\n  \"exe\": " + q(M.Exe) + ",\n  \"updateRepo\": " + q(M.UpdateRepo)
                 + (env.IsSandbox ? ",\n  \"sandbox\": " + q(env.Sandbox) : "") + "\n}\n";
        }

        void WriteUninstallEntry(string dir)
        {
            using (var k = env.UninstallHive.CreateSubKey(env.UninstallKey(M.Id)))
            {
                string un = Quote(Path.Combine(dir, SetupExeName)) + " --uninstall" + (env.IsSandbox ? " /sandbox=" + Quote(env.Sandbox) : "");
                k.SetValue("DisplayName", M.Name);
                k.SetValue("DisplayVersion", M.Version);
                k.SetValue("Publisher", M.Publisher);
                k.SetValue("DisplayIcon", Path.Combine(dir, M.Exe) + ",0");
                k.SetValue("InstallLocation", dir);
                k.SetValue("UninstallString", un);
                k.SetValue("QuietUninstallString", un + " /silent");
                k.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, pkg.AppBytes / 1024), RegistryValueKind.DWord);
                k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                k.SetValue("DesktopShortcut", desktopShortcut ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("Comments", M.Text(M.Description, "en"));
            }
        }

        public static string Quote(string s) => "\"" + s + "\"";

        public static bool PointsInto(string lnk, string dir)
        {
            var t = Shortcut.TargetOf(lnk);
            return t != null && t.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static void RunExe(string exe, string args, string dir)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, WorkingDirectory = dir }))
                    if (!p.WaitForExit(30000)) Log.Write("run: " + args + " still running after 30 s");
                Log.Write("run: " + Path.GetFileName(exe) + " " + args + " done");
            }
            catch (Exception e) { Log.Write("run: " + args + " failed: " + e.Message); }
        }

        static string SafeCombine(string root, string rel)
        {
            string full = Path.GetFullPath(Path.Combine(root, rel));
            if (!full.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Bad path in the setup file: " + rel);
            return full;
        }

        void MoveWithRetry(string src, string dst, string dir, CancellationToken ct)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { File.Move(src, dst); return; }
                catch (Exception e) when ((e is IOException || e is UnauthorizedAccessException) && attempt < 8)
                {
                    Log.Write("swap: " + src + " is busy (" + e.Message + "), retrying");
                    if (attempt == 2) Processes.CloseApp(M, dir, env, ct);
                    ct.ThrowIfCancellationRequested();
                    Thread.Sleep(250 + attempt * 150);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    throw new SetupException(Loc.F("error.busy", Path.GetFileName(src)), e);
                }
            }
        }

        /// <summary>Removes ".&lt;Name&gt;.new-*" / ".&lt;Name&gt;.old-*" folders an earlier install or update left next to the install folder.</summary>
        public static void CleanLeftovers(string parent, string name)
        {
            try
            {
                if (!Directory.Exists(parent)) return;
                foreach (var d in Directory.GetDirectories(parent, "." + name + ".*"))
                {
                    var n = Path.GetFileName(d);
                    if (n.StartsWith("." + name + ".new-") || n.StartsWith("." + name + ".old-")) DeleteNowOrAfterExit(d);
                }
            }
            catch { }
        }

        /// <summary>Folders still in use (e.g. the old CreapsSetup.exe that started an update waits for it): removed after this process exits.</summary>
        public static readonly List<string> PendingDeletes = new List<string>();

        public static void DeleteNowOrAfterExit(string dir)
        {
            var name = Path.GetFileName(dir);
            if (!(name.StartsWith(".") && (name.Contains(".old-") || name.Contains(".new-"))))
                throw new InvalidOperationException("Only uniquely named .old-/.new- folders may be deleted after exit: " + dir);
            TryDelete(dir);
            if (!Directory.Exists(dir)) return;
            lock (PendingDeletes) if (!PendingDeletes.Contains(dir)) PendingDeletes.Add(dir);
            Log.Write("cleanup: " + dir + " is still in use, removed after exit");
        }

        public static void TryDelete(string dir)
        {
            for (int i = 0; i < 5; i++)
            {
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return; }
                catch (Exception e) { if (i == 4) Log.Write("cleanup: could not delete " + dir + ": " + e.Message); Thread.Sleep(200); }
            }
        }

        public static void TryDeleteFile(string f)
        {
            try { if (File.Exists(f)) File.Delete(f); } catch (Exception e) { Log.Write("cleanup: " + e.Message); }
        }

        public static void RemoveEmptyDirs(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var d in Directory.GetDirectories(dir)) RemoveEmptyDirs(d);
            try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
        }
    }

    /// <summary>Values of one registry key, so a failed upgrade can put them back.</summary>
    sealed class RegistrySnapshot
    {
        RegistryKey hive; string key; List<Tuple<string, object, RegistryValueKind>> values;

        public static RegistrySnapshot Take(RegistryKey hive, string key)
        {
            var s = new RegistrySnapshot { hive = hive, key = key };
            using (var k = hive.OpenSubKey(key))
                if (k != null) s.values = k.GetValueNames().Select(n => Tuple.Create(n, k.GetValue(n, null, RegistryValueOptions.DoNotExpandEnvironmentNames), k.GetValueKind(n))).ToList();
            return s;
        }

        public void Restore()
        {
            Env.DeleteKeyTree(key, hive);
            if (values == null) return;
            using (var k = hive.CreateSubKey(key))
                foreach (var v in values) k.SetValue(v.Item1, v.Item2, v.Item3);
        }
    }
}

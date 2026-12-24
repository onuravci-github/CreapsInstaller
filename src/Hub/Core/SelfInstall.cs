using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>
    /// The Hub is a single exe people download (it used to keep running from Downloads). On start it installs itself for the
    /// current user, without administrator rights:
    ///   %LOCALAPPDATA%\Programs\Creaps Hub\CreapsHub.exe, Start menu + desktop shortcut, HKCU\Software\Creaps\Hub "Path"
    ///   (the apps use it to open the Hub, see CreapsLinks.cs), and an entry in Windows' "Installed apps" (HKCU uninstall key).
    /// Started from anywhere else, it copies itself there, starts that copy and quits; the copy moves the downloaded file to
    /// the Recycle Bin when it sits in the Downloads folder (so it doesn't stay there).
    /// </summary>
    public static class SelfInstall
    {
        public const string Id = "Creaps.Hub";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Id;
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static string Dir => CreapsLinks.HubInstallDir;
        public static string InstalledExe => Path.Combine(Dir, "CreapsHub.exe");
        static string StartMenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Creaps Hub.lnk");
        static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Creaps Hub.lnk");

        public static bool IsInstalledCopy => string.Equals(Path.GetFullPath(Paths.Exe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Called first thing on a normal start. True: this process handed over to the installed copy and must quit now.
        /// </summary>
        public static bool Run(string[] args)
        {
            try
            {
                if (IsInstalledCopy)
                {
                    Register();
                    var from = args.FirstOrDefault(a => a.StartsWith("--installed-from="))?.Substring("--installed-from=".Length).Trim('"');
                    if (!string.IsNullOrEmpty(from)) RemoveDownloaded(from);
                    return false;
                }
                // A copy elsewhere (Downloads, desktop...): install, unless the installed one is newer or the same.
                string mine = HubInfo.Version, theirs = FileVersion(InstalledExe);
                bool copy = theirs == null || UpdateCheck.CompareVersions(mine, theirs) > 0;
                if (copy)
                {
                    Directory.CreateDirectory(Dir);
                    if (File.Exists(InstalledExe))
                    {
                        // a running Hub keeps its exe open, but it may be renamed (as the self-update does)
                        try { File.Delete(InstalledExe); } catch { SelfUpdate.MoveAside(InstalledExe); }
                    }
                    File.Copy(Paths.Exe, InstalledExe);
                    Log.Write("install: copied " + Paths.Exe + " (" + mine + ") -> " + InstalledExe + (theirs != null ? " (was " + theirs + ")" : ""));
                }
                else Log.Write("install: " + InstalledExe + " " + theirs + " is current; handing over");
                var keep = args.Where(a => a.StartsWith("--lang=") || a.StartsWith("--show=") || a == "--minimized" || a == "--updated").ToList();
                keep.Add("\"--installed-from=" + Paths.Exe + "\"");
                Process.Start(new ProcessStartInfo(InstalledExe, string.Join(" ", keep)) { UseShellExecute = true, WorkingDirectory = Dir });
                return true;
            }
            catch (Exception e)
            {
                // Can't install (rare: a locked folder): keep running from here, as before.
                Log.Write("install: failed, running in place: " + e);
                return false;
            }
        }

        static string FileVersion(string exe)
        {
            try
            {
                if (!File.Exists(exe)) return null;
                var v = FileVersionInfo.GetVersionInfo(exe);
                return v.FileMajorPart + "." + v.FileMinorPart + "." + v.FileBuildPart;
            }
            catch { return null; }
        }

        /// <summary>Shortcuts, registry and the "Installed apps" entry; repaired on every start (cheap).</summary>
        static void Register()
        {
            string exe = InstalledExe;
            using (var k = Registry.CurrentUser.CreateSubKey(CreapsLinks.HubKey))
            {
                k.SetValue("Path", exe);
                k.SetValue("Version", HubInfo.Version);
                // The desktop shortcut is made once: if the user deletes it, it stays deleted.
                if (!(k.GetValue("ShortcutsMade") is int made && made == 1))
                {
                    Shortcut(DesktopLink, exe);
                    k.SetValue("ShortcutsMade", 1, RegistryValueKind.DWord);
                }
            }
            if (!File.Exists(StartMenuLink)) Shortcut(StartMenuLink, exe);
            using (var u = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                u.SetValue("DisplayName", "Creaps Hub");
                u.SetValue("DisplayVersion", HubInfo.Version);
                u.SetValue("Publisher", "Creaps");
                u.SetValue("DisplayIcon", exe + ",0");
                u.SetValue("InstallLocation", Dir);
                u.SetValue("UninstallString", "\"" + exe + "\" --uninstall");
                u.SetValue("URLInfoAbout", "https://onuravci-github.github.io");
                u.SetValue("NoModify", 1, RegistryValueKind.DWord);
                u.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                try { u.SetValue("EstimatedSize", (int)(new FileInfo(exe).Length / 1024), RegistryValueKind.DWord); } catch { }
            }
            // "Start with Windows" set by an older Hub that ran from Downloads: point it here.
            using (var r = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (r?.GetValue("CreapsHub") is string v && v.IndexOf(exe, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    r.SetValue("CreapsHub", "\"" + exe + "\" --minimized");
                    Log.Write("install: start-with-Windows moved to " + exe);
                }
        }

        /// <summary>The downloaded copy: to the Recycle Bin once it has quit, only if it sits in Downloads and is ours.</summary>
        static void RemoveDownloaded(string from)
        {
            try
            {
                if (string.Equals(Path.GetFullPath(from), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase)) return;
                string downloads = KnownDownloads();
                bool inDownloads = downloads != null && Path.GetFullPath(from).StartsWith(downloads.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
                bool ours = Path.GetFileName(from).StartsWith("CreapsHub", StringComparison.OrdinalIgnoreCase) && from.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                if (!inDownloads || !ours) { Log.Write("install: left the downloaded copy where it is: " + from); return; }
                var t = new Thread(() =>
                {
                    for (int i = 0; i < 40; i++)   // up to 10 s for the old process to exit
                    {
                        try
                        {
                            if (!File.Exists(from)) return;
                            // a self-update in Downloads leaves the previous exe as .old next to it
                            foreach (var o in Directory.GetFiles(Path.GetDirectoryName(from), Path.GetFileName(from) + ".old*"))
                                try { File.SetAttributes(o, FileAttributes.Normal); File.Delete(o); } catch { }
                            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(from, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                            Log.Write("install: moved the downloaded copy to the Recycle Bin: " + from);
                            return;
                        }
                        catch { Thread.Sleep(250); }
                    }
                    Log.Write("install: couldn't remove " + from);
                }) { IsBackground = false };   // keeps a Hub that hands over and quits alive until it is done
                t.Start();
            }
            catch (Exception e) { Log.Write("install: remove download: " + e.Message); }
        }

        static string KnownDownloads()
        {
            try
            {
                // FOLDERID_Downloads (the user may have moved it)
                var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) == 0) return p;
            }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string path);

        static void Shortcut(string link, string exe)
        {
            try
            {
                var t = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { link });
                var st = sc.GetType();
                st.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exe });
                st.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(exe) });
                st.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exe + ",0" });
                st.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { "Creaps Hub" });
                st.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sc);
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
                Log.Write("install: shortcut " + link);
            }
            catch (Exception e) { Log.Write("install: shortcut " + link + ": " + e.Message); }
        }

        /// <summary>
        /// "CreapsHub.exe --uninstall" (from Windows' Installed apps): removes the Hub itself (not the apps it installed).
        /// Returns the exit code.
        /// </summary>
        public static int Uninstall(bool quiet)
        {
            if (!quiet && MessageBox.Show(L.Get("uninstall.ask"), "Creaps Hub", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return 2;
            // Close a running Hub first.
            foreach (var p in Process.GetProcessesByName("CreapsHub"))
            {
                if (p.Id == Process.GetCurrentProcess().Id) continue;
                try { p.CloseMainWindow(); if (!p.WaitForExit(3000)) p.Kill(); } catch { }
            }
            try { File.Delete(StartMenuLink); } catch { }
            try { File.Delete(DesktopLink); } catch { }
            try { using (var r = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (r?.GetValue("CreapsHub") != null) r.DeleteValue("CreapsHub"); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(CreapsLinks.HubKey, false); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
            Log.Write("uninstall: Hub removed");
            // The exe and the cache folder go once this process has exited.
            string cmd = "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + Dir + "\" & rmdir /s /q \"" + Paths.DefaultRoot + "\"";
            try { Process.Start(new ProcessStartInfo("cmd.exe", cmd) { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() }); } catch { }
            return 0;
        }
    }
}

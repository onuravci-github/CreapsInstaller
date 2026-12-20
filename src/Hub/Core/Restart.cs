using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;

namespace Creaps.Hub
{
    /// <summary>
    /// An app's setup closes the app before updating it. The Hub notes which copies were running and with which
    /// arguments (e.g. Tidy started in the tray with --tray), and starts them again the same way once the update is done.
    /// The Hub itself runs with the user's normal rights, so the apps do too.
    /// </summary>
    public static class Restart
    {
        public sealed class Running { public string Exe, Args; }

        public static List<Running> Snapshot(string dir)
        {
            var list = new List<Running>();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return list;
            string prefix = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            try
            {
                using (var q = new ManagementObjectSearcher("SELECT ExecutablePath, CommandLine FROM Win32_Process"))
                using (var res = q.Get())
                    foreach (ManagementObject o in res)
                        using (o)
                        {
                            var exe = o["ExecutablePath"] as string;
                            if (exe == null || !exe.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                            if (Path.GetFileName(exe).Equals("CreapsSetup.exe", StringComparison.OrdinalIgnoreCase)) continue;
                            var args = ArgsOf(o["CommandLine"] as string);
                            if (list.Exists(r => r.Exe.Equals(exe, StringComparison.OrdinalIgnoreCase) && r.Args == args)) continue;
                            list.Add(new Running { Exe = exe, Args = args });
                        }
            }
            catch (Exception e) { Log.Write("restart: snapshot failed: " + e.Message); }
            if (list.Count > 0) Log.Write("restart: running before update: " + string.Join(", ", list.ConvertAll(r => Path.GetFileName(r.Exe) + (r.Args.Length > 0 ? " " + r.Args : ""))));
            return list;
        }

        /// <summary>The arguments part of a command line (without the program itself).</summary>
        public static string ArgsOf(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return "";
            cmd = cmd.TrimStart();
            int end = cmd.StartsWith("\"") ? cmd.IndexOf('"', 1) : cmd.IndexOf(' ');
            return end < 0 ? "" : cmd.Substring(end + 1).Trim();
        }

        public static void Relaunch(List<Running> list, string dir)
        {
            foreach (var r in list)
            {
                // the exe may have moved with the update (rare): look for it by name in the install folder
                var exe = File.Exists(r.Exe) ? r.Exe : dir == null ? null : Path.Combine(dir, Path.GetFileName(r.Exe));
                if (exe == null || !File.Exists(exe)) { Log.Write("restart: " + r.Exe + " not found"); continue; }
                try
                {
                    Process.Start(new ProcessStartInfo(exe, r.Args) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) })?.Dispose();
                    Log.Write("restart: opened " + Path.GetFileName(exe) + (r.Args.Length > 0 ? " " + r.Args : ""));
                }
                catch (Exception e) { Log.Write("restart: " + exe + ": " + e.Message); }
            }
        }
    }
}

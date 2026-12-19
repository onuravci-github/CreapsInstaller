using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Creaps.Setup.Engine
{
    /// <summary>Finds and closes the app's running processes: politely first (quit command, WM_CLOSE), then forcibly.</summary>
    public static class Processes
    {
        public static string ImagePath(Process p)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, p.Id);
            if (h == IntPtr.Zero) return null;
            try
            {
                var sb = new StringBuilder(1024);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
            }
            finally { CloseHandle(h); }
        }

        /// <summary>Processes whose executable lives in <paramref name="dir"/> (any name).</summary>
        public static List<Process> InFolder(string dir)
        {
            var prefix = dir.TrimEnd('\\') + "\\";
            var list = new List<Process>();
            int self = Process.GetCurrentProcess().Id;
            foreach (var p in Process.GetProcesses())
            {
                if (p.Id == self) { p.Dispose(); continue; }
                var path = ImagePath(p);
                if (path != null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) list.Add(p);
                else p.Dispose();
            }
            return list;
        }

        /// <summary>Running processes with this exe name, wherever they live (used for conflict warnings only).</summary>
        public static bool IsRunning(string exeName)
        {
            var n = Path.GetFileNameWithoutExtension(exeName);
            var ps = Process.GetProcessesByName(n);
            bool any = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            return any;
        }

        /// <summary>Closes everything running from the install folder. Returns false if something survived.</summary>
        public static bool CloseApp(Manifest m, string dir, Env env, CancellationToken ct)
        {
            // Our own uninstaller in that folder (the parent that waits for a silent uninstall) is not the app.
            var ours = Path.Combine(dir, Installer.SetupExeName);
            var running = InFolder(dir).Where(p => !string.Equals(ImagePath(p), ours, StringComparison.OrdinalIgnoreCase)).ToList();
            if (running.Count == 0) return true;
            Log.Write("close: running from install folder: " + string.Join(", ", running.Select(p => p.ProcessName + "#" + p.Id)));

            // 1. The app's own quit command (handles tray apps that ignore WM_CLOSE).
            var exe = Path.Combine(dir, m.Exe);
            // Only when the app itself runs: on an app without that switch it would just start it.
            bool appRunning = running.Any(p => string.Equals(ImagePath(p), exe, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrEmpty(m.QuitArgs) && appRunning && File.Exists(exe))
            {
                try
                {
                    var psi = new ProcessStartInfo(exe, m.QuitArgs) { UseShellExecute = false, WorkingDirectory = dir };
                    if (env.IsSandbox) psi.EnvironmentVariables["CREAPS_DATA_DIR"] = env.SandboxEnvDataDir;
                    using (var q = Process.Start(psi)) q.WaitForExit(5000);
                    Log.Write("close: ran " + m.Exe + " " + m.QuitArgs);
                }
                catch (Exception e) { Log.Write("close: quit command failed: " + e.Message); }
                if (WaitAll(running, 5000, ct)) return true;
            }

            // 2. WM_CLOSE to every top-level window of each process (visible or hidden).
            foreach (var p in running.Where(p => !HasExited(p)))
            {
                foreach (var hwnd in WindowsOf(p.Id)) PostMessage(hwnd, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
            }
            if (WaitAll(running, 6000, ct)) return true;

            // 3. Force.
            foreach (var p in running.Where(p => !HasExited(p)))
            {
                try { Log.Write("close: killing " + p.ProcessName + "#" + p.Id); p.Kill(); } catch (Exception e) { Log.Write("close: kill failed: " + e.Message); }
            }
            bool ok = WaitAll(running, 5000, ct);
            // Anything new that started meanwhile (e.g. a helper) is killed too.
            foreach (var p in InFolder(dir).Where(p => !string.Equals(ImagePath(p), ours, StringComparison.OrdinalIgnoreCase)))
            { try { p.Kill(); p.WaitForExit(3000); } catch { } ok &= HasExited(p); }
            return ok;
        }

        static bool HasExited(Process p) { try { return p.HasExited; } catch { return true; } }

        static bool WaitAll(List<Process> ps, int ms, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                if (ps.All(HasExited)) return true;
                ct.ThrowIfCancellationRequested();
                Thread.Sleep(100);
            }
            return ps.All(HasExited);
        }

        static List<IntPtr> WindowsOf(int pid)
        {
            var list = new List<IntPtr>();
            EnumWindows((h, l) =>
            {
                GetWindowThreadProcessId(h, out uint owner);
                if (owner == pid) list.Add(h);
                return true;
            }, IntPtr.Zero);
            return list;
        }

        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    }
}

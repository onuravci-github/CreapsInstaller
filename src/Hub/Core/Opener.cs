using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Creaps.Hub
{
    /// <summary>
    /// Who opened the Hub? The apps start CreapsHub.exe from their settings ("Open Creaps Hub"), so the program that started this
    /// one tells which app it was; "--show=Creaps.Tidy" (or "--show=hub") says it directly. A second start passes it to the Hub
    /// that is already open through a small file, read when that one is asked to show itself.
    /// </summary>
    public static class Opener
    {
        static string HandOver => Path.Combine(Paths.Root, "show.txt");

        /// <summary>An app's id, "hub", or the path of the program that started this one; null when Windows started it (Start menu, shortcut).</summary>
        public static string Find(string[] args)
        {
            var said = args.FirstOrDefault(a => a.StartsWith("--show="))?.Substring("--show=".Length).Trim('"');
            return string.IsNullOrEmpty(said) ? ParentProgram() : said;
        }

        public static void Leave(string what)
        {
            try { if (what == null) File.Delete(HandOver); else File.WriteAllText(Path.Combine(Paths.Dir(Paths.Root), "show.txt"), what, Encoding.UTF8); }
            catch (Exception e) { Log.Write("opener: " + e.Message); }
        }

        /// <summary>What the second start left; null when there is nothing (or it is old).</summary>
        public static string Take()
        {
            try
            {
                if (!File.Exists(HandOver)) return null;
                bool fresh = (DateTime.UtcNow - File.GetLastWriteTimeUtc(HandOver)).TotalSeconds < 30;
                var s = File.ReadAllText(HandOver, Encoding.UTF8);
                File.Delete(HandOver);
                return fresh ? s : null;
            }
            catch (Exception e) { Log.Write("opener: " + e.Message); return null; }
        }

        static string ParentProgram()
        {
            try
            {
                var info = new ProcessBasicInformation();
                if (NtQueryInformationProcess(GetCurrentProcess(), 0, ref info, Marshal.SizeOf(typeof(ProcessBasicInformation)), out _) != 0) return null;
                var h = OpenProcess(0x1000, false, (int)info.Parent);   // PROCESS_QUERY_LIMITED_INFORMATION
                if (h == IntPtr.Zero) return null;
                try
                {
                    // its number may belong to a newer program by now: the one that started us is older
                    if (!GetProcessTimes(h, out long theirs, out _, out _, out _) || !GetProcessTimes(GetCurrentProcess(), out long ours, out _, out _, out _) || theirs > ours) return null;
                    var sb = new StringBuilder(1024); int n = sb.Capacity;
                    return QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null;
                }
                finally { CloseHandle(h); }
            }
            catch (Exception e) { Log.Write("opener: " + e.Message); return null; }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ProcessBasicInformation { public IntPtr ExitStatus, Peb, Affinity, Priority, Id, Parent; }
        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr p, int what, ref ProcessBasicInformation info, int size, out int got);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr p, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder name, ref int size);
    }
}

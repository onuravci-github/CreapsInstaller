namespace Creaps.Hub;

/// <summary>Running copies of an app: found by the path of their program, closed politely, opened again the same way.</summary>
public static class Restart
{
    public sealed class Running { public int Pid; public string Exe, Args; }

    /// <summary>Tests: stands in for the process list and for closing apps on a system without them.</summary>
    public static Func<string, List<Running>> TestList;
    public static Action<Running> TestQuit;

    /// <summary>The running programs of this package. Null when that can't be found out: then it counts as running.</summary>
    public static List<Running> Snapshot(string bundle)
    {
        if (TestList != null) return TestList(bundle);
        // "-ww": never shortened
        var (exit, output) = Sys.Tool("/bin/ps", 30_000, "-axww", "-o", "pid=,args=");
        if (exit == 0 && output.Length > 0) return Parse(output, bundle);
        Log.Write("processes: ps answered " + exit + " " + output.Trim());
        return null;
    }

    /// <summary>The app is open and past its start-up, or the user has allowed it and it is running.</summary>
    public static bool HasStarted(string bundle)
    {
        if (Snapshot(bundle) is not { Count: > 0 } l) return false;
        if (TestList != null) return true;
        return Native.GetQuarantine(bundle) is { } m && Sys.TryFlags(m, out int f) && (f & 0x40) != 0 || l.Any(r => Native.FinishedLaunching(r.Pid));
    }

    public static bool IsRunning(string bundle) => Snapshot(bundle) is not { Count: 0 };

    /// <summary>Lines like "  812 /Applications/Tidy.app/Contents/MacOS/Tidy --tray".</summary>
    public static List<Running> Parse(string ps, string bundle)
    {
        var l = new List<Running>();
        string programs = bundle.TrimEnd('/') + "/Contents/";
        foreach (var raw in ps.Split('\n'))
        {
            var line = raw.TrimStart(); int sp = line.IndexOf(' ');
            if (sp < 1 || !int.TryParse(line[..sp], out int pid)) continue;
            var cmd = line[(sp + 1)..].TrimStart();
            if (!cmd.StartsWith(programs, StringComparison.Ordinal)) continue;
            // the program's own name has no spaces in any Creaps app; what follows are the arguments
            int end = cmd.IndexOf(' ', programs.Length);
            l.Add(new Running { Pid = pid, Exe = end < 0 ? cmd : cmd[..end], Args = end < 0 ? "" : cmd[(end + 1)..].Trim() });
        }
        return l;
    }

    /// <summary>
    /// Asks the app to quit and waits. False when it is still open (it may be asking to save something): it is never forced.
    /// Asked once; again only while macOS says that the question wasn't delivered.
    /// </summary>
    public static bool Close(string bundle, int seconds = 20)
    {
#if LOCAL_TESTS
        seconds = Math.Min(seconds, MacTests.closeSeconds);
#endif
        var program = AppBundle.Read(bundle)?.ExecutablePath;
        var start = DateTime.UtcNow; var end = start.AddSeconds(seconds);
        var asked = new HashSet<int>(); string last = null;
        for (; ; Thread.Sleep(250))
        {
            var now = Snapshot(bundle);
            if (now is { Count: 0 }) { if (asked.Count > 0) Log.Write($"close: closed after {(DateTime.UtcNow - start).TotalSeconds:0.0} s"); return true; }
            if (now != null)
            {
                bool main = false;
                foreach (var r in now)
                {
                    // the app itself, also when macOS doesn't know it (yet): never ended by a signal
                    if (r.Exe == program || program == null) main = true;
                    if (asked.Contains(r.Pid)) { main = true; continue; }
                    if (TestQuit != null) { asked.Add(r.Pid); TestQuit(r); main = true; continue; }
                    var answer = Native.AskToQuit(r.Pid, (DateTime.UtcNow - start).TotalSeconds > seconds * 0.4, out var state);
                    if (answer != Native.Quit.Unknown) main = true;
                    if (answer == Native.Quit.Sent) asked.Add(r.Pid);
                    if (r.Pid + state != last) Log.Write("close: " + r.Exe + " (" + r.Pid + "): " + state);
                    last = r.Pid + state;
                }
                // the app is gone, a helper of it (no windows, nothing to save) is left
                if (!main) foreach (var r in now) { Log.Write("close: ending the helper " + r.Exe); Native.Terminate(r.Pid); }
            }
            if (DateTime.UtcNow > end) { Log.Write("close: still open: " + (now == null ? "ps doesn't answer" : string.Join(", ", now.Select(r => r.Exe + " (" + r.Pid + ")")))); return false; }
        }
    }

    /// <summary>Opens the app again with the arguments its main program had (e.g. in the menu bar only).</summary>
    public static void Relaunch(List<Running> before, string bundle)
    {
        var main = before.FirstOrDefault(r => r.Exe.Contains("/MacOS/")) ?? before[0];
        Sys.Open(bundle, main.Args.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Log.Write("restart: opened " + bundle + " " + main.Args);
    }
}

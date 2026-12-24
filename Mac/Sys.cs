using System.Diagnostics;
using System.IO.Compression;

namespace Creaps.Hub;

/// <summary>Files, tools and other apps on a Mac. On Windows (development preview, tests) only what a sandbox folder needs works.</summary>
public static class Sys
{
    public static readonly bool Mac = OperatingSystem.IsMacOS();
    public static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Where apps live, best place first. Tests point this at a sandbox.</summary>
    public static string[] AppFolders = { "/Applications", Path.Combine(Home, "Applications") };
    /// <summary>~/Library (settings, caches, login items of the apps). Tests point this at a sandbox.</summary>
    public static string Library = Path.Combine(Home, "Library");
    /// <summary>Tests: "deleted" items go here instead of the real Trash.</summary>
    public static string TestTrash;

    /// <summary>For work on files: no time limit, a slow disk must not leave half an app.</summary>
    const int NoLimit = -1;

    public static (int exit, string output) Tool(string exe, int timeoutMs, params string[] args)
    {
        if (!Mac) return (-1, "");
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } return (-1, "timed out"); }
            return (p.ExitCode, o.Result + e.Result);
        }
        catch (Exception x) { return (-1, x.Message); }
    }

    /// <summary>Unpacks a zip. On a Mac with ditto: it keeps links, permissions and the signature.</summary>
    public static void Unzip(string zip, string folder)
    {
        Directory.CreateDirectory(folder);
        if (!Mac) { ZipFile.ExtractToDirectory(zip, folder); return; }
        var (exit, output) = Tool("/usr/bin/ditto", NoLimit, "-x", "-k", zip, folder);
        if (exit != 0) throw new InvalidDataException("ditto: " + output.Trim());
    }

    /// <summary>Moves a folder; copies it when the destination is on another disk.</summary>
    public static void MoveFolder(string from, string to)
    {
        try { Directory.Move(from, to); }
        catch (IOException) when (Mac && Directory.Exists(from) && !Directory.Exists(to))
        {
            var (exit, output) = Tool("/usr/bin/ditto", NoLimit, from, to);
            if (exit != 0) { TryDelete(to); throw new IOException("ditto: " + output.Trim()); }
            TryDelete(from);
        }
    }

    public static void TryDelete(string dir) { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception e) { Log.Write("cleanup: " + dir + ": " + e.Message); } }

    /// <summary>To the Trash. Null on success, otherwise the reason.</summary>
    public static string Trash(string path)
    {
        if (TestTrash == null) return Native.Trash(path);
        try
        {
            Directory.CreateDirectory(TestTrash);
            var to = Path.Combine(TestTrash, Guid.NewGuid().ToString("N")[..6] + " " + Path.GetFileName(path));
            if (Directory.Exists(path)) Directory.Move(path, to); else File.Move(path, to);
            return null;
        }
        catch (Exception e) { return e.Message; }
    }

    /// <summary>Tests with made-up apps: nothing is really opened.</summary>
    public static Func<string, bool> TestOpen;

    public static bool Open(string bundle, string[] args = null)
    {
        if (TestOpen != null) return TestOpen(bundle);
        if (!Mac) return false;
        var l = new List<string> { bundle };
        if (args is { Length: > 0 }) { l.Add("--args"); l.AddRange(args); }
        var (exit, output) = Tool("/usr/bin/open", 30_000, l.ToArray());
        if (exit != 0) Log.Write("open: " + bundle + ": " + output.Trim());
        return exit == 0;
    }

    public static void Reveal(string path) => Tool("/usr/bin/open", 10_000, "-R", path);

    /// <summary>System Settings, Privacy &amp; Security: at the end of the page ("Open Anyway") or its App Management list.</summary>
    public static void OpenSecuritySettings(bool appManagement = false) =>
        Tool("/usr/bin/open", 10_000, "x-apple.systempreferences:com.apple.preference.security?" + (appManagement ? "Privacy_AppBundles" : "Security"));

    // ---------- the check macOS does before a downloaded app opens for the first time ----------

    /// <summary>
    /// Marks everything in the bundle as downloaded, as a browser would. Files an app downloads by itself carry no mark, and
    /// macOS then opens them without its check; the Hub doesn't want to go around that. 0181 = downloaded + already in its place
    /// (0100: what Finder adds when the user moves an app to Applications, so it isn't run from a temporary read-only copy).
    /// </summary>
    public static void MarkDownloaded(string bundle)
    {
        if (!Mac) return;
#if LOCAL_TESTS
        if (TestAllowed) return;
#endif
        var mark = $"0181;{DateTimeOffset.UtcNow.ToUnixTimeSeconds():x8};Creaps Hub;{Guid.NewGuid().ToString().ToUpperInvariant()}";
        // links are neither marked nor followed
        var opt = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
        foreach (var f in Directory.EnumerateFileSystemEntries(bundle, "*", opt)) Native.SetQuarantine(f, mark);
        if (!Native.SetQuarantine(bundle, mark) || Native.GetQuarantine(bundle) == null) throw new IOException("couldn't mark the app as downloaded");
    }

    static readonly Dictionary<string, bool> assessed = new();
#if LOCAL_TESTS
    /// <summary>Tests on a build machine, where nobody can press "Open Anyway": packages count as allowed.</summary>
    public static bool TestAllowed;
#endif
    /// <summary>Tests: the answer for NeedsApproval on a system without Gatekeeper.</summary>
    public static Func<string, bool> TestNeedsApproval;

    /// <summary>Will macOS stop this app at its next opening until the user allows it? (No for signed and notarized apps.)</summary>
    /// <param name="wait">False: answers at once, and refreshes the app list when macOS has said otherwise.</param>
    public static bool NeedsApproval(string bundle, bool wait)
    {
        if (TestNeedsApproval != null) return TestNeedsApproval(bundle);
        var mark = Native.GetQuarantine(bundle);
        if (mark == null || !TryFlags(mark, out int flags) || (flags & 0x40) != 0) return false;   // 0040: the user has allowed it
        // the mark has an id of its own for every download
        lock (assessed) if (assessed.TryGetValue(mark, out var known)) return known;
        bool Ask()
        {
            bool blocked = Tool("/usr/sbin/spctl", 30_000, "--assess", "--type", "execute", bundle).exit != 0;
            lock (assessed) assessed[mark] = blocked;
            return blocked;
        }
        if (wait) return Ask();
        lock (assessed) assessed[mark] = true;
        Task.Run(() => { if (!Ask()) Notify.Ui(() => HubModel.Current?.RefreshInstalled()); });
        return true;
    }

    public static bool TryFlags(string mark, out int flags) => int.TryParse(mark.Split(';')[0], System.Globalization.NumberStyles.HexNumber, null, out flags);

#if LOCAL_TESTS
    /// <summary>Tests with made-up programs that can't be signed.</summary>
    public static bool SkipSignature;
#else
    const bool SkipSignature = false;
#endif

    /// <summary>The seal of the bundle is whole (an ad-hoc signature has no name, but still shows damage). Null when fine.</summary>
    public static string SignatureProblem(string bundle)
    {
        if (!Mac || SkipSignature) return null;
        var (exit, output) = Tool("/usr/bin/codesign", NoLimit, "--verify", "--strict", bundle);
        return exit == 0 ? null : output.Trim().Length > 0 ? output.Trim() : "codesign answered " + exit;
    }
}

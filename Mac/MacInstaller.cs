using Creaps.Updates;

namespace Creaps.Hub;

/// <summary>Why an install stopped: a text for the user (see MacTexts) and the details for the log.</summary>
public sealed class InstallException : Exception
{
    public readonly string Key;
    public InstallException(string key, string details) : base(details) => Key = key;
}

/// <summary>
/// Puts a checked download into the Applications folder:
///   unpack into a temporary folder → is it the expected app? → mark it as downloaded → move it next to its place →
///   close the running app → old version aside → new one in → old one gone.
/// Whatever fails, the old version is where it was. Nothing outside the app's own package is touched.
/// </summary>
public static class MacInstaller
{
    const string Prefix = ".creaps-hub-";
    const string OldFolder = "old", NewFolder = "new";
#if LOCAL_TESTS
    /// <summary>Tests: throws at this step ("swap").</summary>
    public static string FailAt;
#endif

    /// <summary>The new version, ready in a hidden folder next to where it goes.</summary>
    public sealed class Staged
    {
        public string Folder, NewApp, OldApp, Target;
        public bool NeedsApproval;
        public void Discard() => Sys.TryDelete(Folder);
    }

    /// <summary>Unpacks and checks the zip. target: the folder of the installed copy, or null for a new install.</summary>
    public static Staged Stage(string zip, string id, string bundleName, string version, string currentFolder)
    {
        string work = Path.Combine(Path.GetDirectoryName(zip), "unpacked"), appName = bundleName + ".app";
        Staged s = null;
        try
        {
            try { Sys.Unzip(zip, work); }
            catch (Exception e) when (e is not InstallException) { throw new InstallException("err.package", "unpack: " + e.Message); }
            var fresh = Path.Combine(work, appName);
            var others = Directory.GetFileSystemEntries(work).Select(Path.GetFileName).Where(n => n != appName && n != "__MACOSX").ToList();
            var b = AppBundle.Read(fresh);
            if (b == null || others.Count > 0) throw new InstallException("err.package", "expected only " + appName + " in the package" + (others.Count > 0 ? ", found " + string.Join(", ", others) : ""));
            if (b.Problem(id, version) is string why) throw new InstallException("err.package", why);
            var kinds = b.Machines();
            if (kinds != null && !kinds.Contains(MacPackages.Arch)) throw new InstallException("err.package", "made for " + string.Join("+", kinds) + ", this Mac is " + MacPackages.Arch);
            if (b.TooNew) throw new InstallException("err.system", "needs macOS " + b.MinimumSystem);
            if (Sys.SignatureProblem(fresh) is string broken) throw new InstallException("err.package", "signature: " + broken);
            Sys.MarkDownloaded(fresh);

            var target = Place(id, bundleName, currentFolder);
            var dir = Path.GetDirectoryName(target);
            var folder = Path.Combine(dir, Prefix + Guid.NewGuid().ToString("N")[..8]);
            s = new Staged { Folder = folder, NewApp = Path.Combine(folder, NewFolder, appName), OldApp = Path.Combine(folder, OldFolder, appName), Target = target };
            Directory.CreateDirectory(Path.Combine(folder, NewFolder)); Directory.CreateDirectory(Path.Combine(folder, OldFolder));
            Sys.MoveFolder(fresh, s.NewApp);
            s.NeedsApproval = Sys.NeedsApproval(s.NewApp, wait: true);
            Log.Write("install: " + bundleName + " " + version + " checked, goes to " + target);
            return s;
        }
        catch { s?.Discard(); throw; }
        finally { Sys.TryDelete(work); }
    }

    /// <summary>"/Applications/Tidy.app": a folder that can be written to, with nothing foreign at that name.</summary>
    public static string Place(string id, string bundleName, string currentFolder)
    {
        var target = Path.Combine(Folder(currentFolder), bundleName + ".app");
        CheckPlace(target, id);
        return target;
    }

    /// <summary>Something else with the same name (another maker's "Bridge.app") is never replaced.</summary>
    static void CheckPlace(string target, string id)
    {
        if (!Directory.Exists(target) && !File.Exists(target)) return;
        var there = AppBundle.Read(target);
        if (there?.Id != id) throw new InstallException("err.taken", target + " belongs to " + (there?.Id ?? "something else"));
    }

    /// <summary>Replaces the installed app. The app must be closed.</summary>
    public static void Swap(Staged s, string id)
    {
        bool moved = false;
        try
        {
            CheckPlace(s.Target, id);
            if (Directory.Exists(s.Target)) { Directory.Move(s.Target, s.OldApp); moved = true; }
#if LOCAL_TESTS
            if (FailAt == "swap") throw new IOException("test: failed in the middle");
#endif
            Directory.Move(s.NewApp, s.Target);
            // from here on the old one is rubbish: under another name Recover never brings it back
            if (moved) try { Directory.Move(Path.GetDirectoryName(s.OldApp), Path.Combine(s.Folder, "done")); } catch (Exception e) { Log.Write("install: " + e.Message); }
            Log.Write("install: in place: " + s.Target);
        }
        catch (Exception e)
        {
            if (moved && !Directory.Exists(s.Target))
            {
                try { Directory.Move(s.OldApp, s.Target); Log.Write("install: old version put back"); }
                catch (Exception x) { Log.Write("install: OLD VERSION IS IN " + s.OldApp + ": " + x.Message); s.Folder = null; }   // never deleted
            }
            if (e is InstallException) throw;
            throw new InstallException(IsDenied(e) ? "err.appmanagement" : "err.replace", e.Message);
        }
        finally { if (s.Folder != null) s.Discard(); }
    }

    static bool IsDenied(Exception e) => e is UnauthorizedAccessException || e is IOException && (e.Message.Contains("not permitted", StringComparison.OrdinalIgnoreCase) || e.Message.Contains("denied", StringComparison.OrdinalIgnoreCase));

    /// <summary>Where the app goes: where it is now; a new one to /Applications, else ~/Applications (a user without administrator rights).</summary>
    static string Folder(string current)
    {
        // an app another user put there: a second copy elsewhere would only confuse
        if (current != null) return Writable(current) ? current : throw new InstallException("err.folderOther", "can't write to " + current);
        foreach (var d in Sys.AppFolders)
            if (Writable(d)) return d;
        throw new InstallException("err.folder", "no Applications folder can be written to");
    }

    static bool Writable(string dir)
    {
        try
        {
            // the user's own Applications folder may not exist yet; /Applications always does
            if (!Directory.Exists(dir)) { if (dir != Sys.AppFolders[^1]) return false; Directory.CreateDirectory(dir); }
            var probe = Path.Combine(dir, Prefix + "probe-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(probe); Directory.Delete(probe);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException) { Log.Write("install: can't write to " + dir + ": " + e.Message); return false; }
    }

    /// <summary>After a crash or power cut in the middle: an app that was moved aside comes back, leftovers go.</summary>
    public static void Recover()
    {
        foreach (var dir in Sys.AppFolders)
        {
            string[] left;
            try { left = Directory.Exists(dir) ? Directory.GetDirectories(dir, Prefix + "*") : Array.Empty<string>(); } catch { continue; }
            foreach (var f in left)
            {
                try
                {
                    // a folder made in the last minutes may belong to a running install or to the Hub's own update
                    if ((DateTime.UtcNow - Directory.GetCreationTimeUtc(f)).TotalMinutes < 10) continue;
                    bool kept = false;
                    var old = Path.Combine(f, OldFolder);
                    foreach (var app in Directory.Exists(old) ? Directory.GetDirectories(old, "*.app") : Array.Empty<string>())
                    {
                        var home = Path.Combine(dir, Path.GetFileName(app));
                        if (Directory.Exists(home)) continue;
                        try { Directory.Move(app, home); Log.Write("recover: put back " + home); } catch (Exception e) { kept = true; Log.Write("recover: " + app + ": " + e.Message); }
                    }
                    if (!kept) Sys.TryDelete(f);
                }
                catch (Exception e) { Log.Write("recover: " + f + ": " + e.Message); }
            }
        }
    }
}

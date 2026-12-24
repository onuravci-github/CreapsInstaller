using Creaps.Updates;

namespace Creaps.Hub;

/// <summary>
/// Replaces the Hub's own app package: downloaded, checked and put next to its place like any app; a small script swaps the two
/// once this process has ended and opens the Hub again. The old Hub comes back if the new one can't be put in place.
/// </summary>
public static partial class SelfUpdate
{
    public const string BundleName = "Creaps Hub", Id = "Creaps.Hub";
    static string Asset(string version) => MacPackages.FileName("CreapsHub", version);

    /// <summary>"/Applications/Creaps Hub.app", or null when the Hub runs from Downloads, a disk image or a development folder.</summary>
    public static string Bundle => Running is { } app && Sys.AppFolders.Contains(Path.GetDirectoryName(app)) ? app : null;

    /// <summary>The app package this Hub runs from, wherever it is; null in a development folder.</summary>
    public static string Running
    {
        get
        {
            if (!Sys.Mac) return null;
            var b = AppContext.BaseDirectory; int i = b.IndexOf(".app/", StringComparison.Ordinal);
            return i < 0 ? null : b[..(i + 4)];
        }
    }
    public static bool CanUpdate => Bundle != null;

    /// <summary>
    /// $1 process to wait for, $2 the app, $3 the hidden folder with new/ and old/, $4 "1": macOS will ask (open the settings page too).
    /// Paths are arguments, never part of the script.
    /// </summary>
    public const string Script = """
        i=0
        while kill -0 "$1" 2>/dev/null; do sleep 0.2; i=$((i+1)); [ $i -gt 150 ] && { rm -rf "$3"; exit 1; }; done
        n=$(basename "$2")
        if mv "$2" "$3/old/$n"; then
          if mv "$3/new/$n" "$2"; then ok=1; mv "$3/old" "$3/done"; else mv "$3/old/$n" "$2"; fi
        fi
        if [ "$ok" = 1 ]; then
          open "$2" --args --updated
          [ "$4" = 1 ] && open "x-apple.systempreferences:com.apple.preference.security?Security"
        else
          open "$2" --args --update-failed
        fi
        [ -d "$2" ] && rm -rf "$3"
        """;

    /// <summary>Null: the script waits for this Hub to quit. Otherwise a text key.</summary>
    /// <param name="progress">(received, total) of the package, while it downloads.</param>
    public static string Apply(Found f, Action<long, long> progress = null)
    {
        string work = Paths.Dir(Path.Combine(Paths.Downloads, "hub-" + Guid.NewGuid().ToString("N")[..8]));
        MacInstaller.Staged s = null;
        try
        {
            var bundle = Bundle ?? throw new InstallException("err.hub", "not in Applications");
            // before the download: can the Hub be replaced where it is?
            if (MacInstaller.Place(Id, BundleName, Path.GetDirectoryName(bundle)) != bundle) throw new InstallException("err.folder", "can't write to " + Path.GetDirectoryName(bundle));
            string name = Asset(f.Version), zip = Path.Combine(work, name), sha = zip + ".sha256";
            UpdateCheck.Download(f.ShaUrl, sha, Net.UserAgent, null, () => false);
            UpdateCheck.Download(f.Url, zip, Net.UserAgent, progress, () => false);
            var expected = UpdateCheck.ExpectedHash(File.ReadAllText(sha), name);
            if (expected == null || expected != UpdateCheck.HexSha256(zip)) throw new InstallException("err.hash", "SHA-256 mismatch");
            s = MacInstaller.Stage(zip, Id, BundleName, f.Version, Path.GetDirectoryName(bundle));
            if (s.Target != bundle) throw new InstallException("err.hub", "can't write to " + Path.GetDirectoryName(bundle));
            Native.SpawnDetached("/bin/sh", "-c", Script, "creaps-hub-update", Environment.ProcessId.ToString(), bundle, s.Folder, s.NeedsApproval ? "1" : "0");
            Log.Write("hub: " + f.Version + " ready, closing to swap");
            return null;
        }
        catch (Exception e)
        {
            Log.Write("hub: update failed: " + e);
            s?.Discard();
            return (e as InstallException)?.Key is "err.hash" or "err.system" or "err.folder" ? ((InstallException)e).Key : e is System.Net.WebException w ? w.Response == null ? "err.offline" : "err.download" : "err.hub";
        }
        finally { Sys.TryDelete(work); }
    }
}

using System;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>
    /// The Hub updates itself from the latest release of its own repository: assets CreapsHub.exe and CreapsHub.exe.sha256.
    /// The running exe is renamed to .old (allowed while it runs), the new one takes its place and starts; .old is removed
    /// at the next start.
    /// </summary>
    public static partial class SelfUpdate
    {
        static string Asset(string version) => "CreapsHub.exe";

        /// <summary>Downloads, verifies and swaps the exe, then starts the new one. Null when that worked, else a text key.</summary>
        /// <param name="progress">(received, total) of the exe, while it downloads.</param>
        public static string Apply(Found f, Action<long, long> progress)
        {
            string exe = Paths.Exe, next = exe + ".new", sha = exe + ".sha256.tmp", old = null;
            try
            {
                UpdateCheck.Download(f.ShaUrl, sha, Net.UserAgent, null, () => false);
                UpdateCheck.Download(f.Url, next, Net.UserAgent, progress, () => false);
                var expected = UpdateCheck.ExpectedHash(File.ReadAllText(sha), "CreapsHub.exe");
                if (expected == null || expected != UpdateCheck.HexSha256(next)) throw new InvalidDataException("SHA-256 mismatch");
                old = MoveAside(exe);
                File.Move(next, exe);
                // keep the language and (test builds) the data folder / fake GitHub, so the new Hub is the same instance
                var keep = Environment.GetCommandLineArgs().Skip(1).Where(x => x.StartsWith("--lang=") || x.StartsWith("--root=") || x.StartsWith("--api=") || x.StartsWith("--catalog="))
                    .Select(x => x.Contains(" ") ? "\"" + x + "\"" : x);
                Process.Start(new ProcessStartInfo(exe, string.Join(" ", new[] { "--updated" }.Concat(keep))) { UseShellExecute = true });
                Log.Write("hub: updated to " + f.Version);
                return null;
            }
            catch (Exception e)
            {
                Log.Write("hub: update failed: " + e);
                try { if (!File.Exists(exe) && old != null && File.Exists(old)) File.Move(old, exe); } catch { }
                return e is InvalidDataException ? "err.hash" : e is System.Net.WebException w ? w.Response == null ? "err.offline" : "err.download" : "err.hub";
            }
            finally { try { File.Delete(sha); File.Delete(next); } catch { } }
        }

        /// <summary>
        /// Renames a (possibly running) exe out of the way and returns the new name. The usual name is "&lt;exe&gt;.old"; when an
        /// earlier one can't be deleted (still running, locked by an antivirus, read-only), a unique "&lt;exe&gt;.old-&lt;n&gt;" is
        /// used instead, so a stuck leftover never blocks an update again.
        /// </summary>
        public static string MoveAside(string exe)
        {
            string old = exe + ".old";
            if (File.Exists(old) && !TryDelete(old)) old = exe + ".old-" + DateTime.Now.Ticks;
            File.Move(exe, old);
            return old;
        }

        static bool TryDelete(string f)
        {
            try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); return true; }
            catch (Exception e) { Log.Write("cleanup: can't delete " + Path.GetFileName(f) + ": " + e.Message); return false; }
        }

        /// <summary>
        /// Removes what earlier updates left behind ("&lt;exe&gt;.old", "&lt;exe&gt;.old-&lt;n&gt;"). Right after an update the old
        /// Hub is still ending, so it tries a few times in the background; locked ones wait for the next start.
        /// </summary>
        public static void CleanUp()
        {
            Task.Run(() =>
            {
                try
                {
                    string exe = Paths.Exe, dir = Path.GetDirectoryName(exe), name = Path.GetFileName(exe);
                    for (int i = 0; i < 6; i++)
                    {
                        var left = Directory.GetFiles(dir, name + ".old*");
                        if (left.Length == 0) return;
                        if (i > 0) Thread.Sleep(1000 * i);
                        foreach (var f in left) TryDelete(f);
                    }
                }
                catch { }
            });
        }
    }
}

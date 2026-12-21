using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>
    /// The Hub updates itself from the latest release of its own repository: assets CreapsHub.exe and CreapsHub.exe.sha256.
    /// The running exe is renamed to .old (allowed while it runs), the new one takes its place and starts; .old is removed
    /// at the next start.
    /// </summary>
    public static class SelfUpdate
    {
        public sealed class Found { public string Version, Url, ShaUrl; }

        public static Found Check(string repo)
        {
            var json = Net.Get(UpdateCheck.ApiBase.TrimEnd('/') + "/repos/" + repo + "/releases/latest", out int status);
            if (json == null) return status == 403 || status == 429 ? FromTag(repo) : null;
            try
            {
                var rel = UpdateCheck.ParseJson(json) as Dictionary<string, object>;
                var tag = rel?["tag_name"] as string;
                if (tag == null || (rel.TryGetValue("draft", out var d) && d is bool db && db)) return null;
                var f = new Found { Version = tag.TrimStart('v', 'V') };
                if (UpdateCheck.CompareVersions(f.Version, HubInfo.Version) <= 0) return null;
                if (rel.TryGetValue("assets", out var ao) && ao is List<object> assets)
                    foreach (var o in assets)
                        if (o is Dictionary<string, object> a && a.TryGetValue("name", out var n))
                        {
                            if ("CreapsHub.exe".Equals(n as string, StringComparison.OrdinalIgnoreCase)) f.Url = a["browser_download_url"] as string;
                            if ("CreapsHub.exe.sha256".Equals(n as string, StringComparison.OrdinalIgnoreCase)) f.ShaUrl = a["browser_download_url"] as string;
                        }
                if (f.Url == null || f.ShaUrl == null || !UpdateCheck.BelongsToRepo(f.Url, repo) || !UpdateCheck.BelongsToRepo(f.ShaUrl, repo)) return null;
                Log.Write("hub: update " + f.Version + " available");
                return f;
            }
            catch (Exception e) { Log.Write("hub: release check: " + e.Message); return null; }
        }

        /// <summary>API over its limit: the tag from the release page; the asset names are always the same.</summary>
        static Found FromTag(string repo)
        {
            var tag = Net.LatestTag(repo);
            if (tag == null) return null;
            var v = tag.TrimStart('v', 'V');
            if (UpdateCheck.CompareVersions(v, HubInfo.Version) <= 0) return null;
            string b = UpdateCheck.DownloadBase.TrimEnd('/') + "/" + repo + "/releases/download/" + tag + "/";
            Log.Write("hub: update " + v + " available (release page)");
            return new Found { Version = v, Url = b + "CreapsHub.exe", ShaUrl = b + "CreapsHub.exe.sha256" };
        }

        /// <summary>Downloads, verifies and swaps the exe, then starts the new one. False when it couldn't.</summary>
        public static bool Apply(Found f)
        {
            string exe = Paths.Exe, next = exe + ".new", sha = exe + ".sha256.tmp", old = null;
            try
            {
                UpdateCheck.Download(f.ShaUrl, sha, Net.UserAgent, null, () => false);
                UpdateCheck.Download(f.Url, next, Net.UserAgent, null, () => false);
                var expected = UpdateCheck.ExpectedHash(File.ReadAllText(sha), "CreapsHub.exe");
                if (expected == null || expected != UpdateCheck.HexSha256(next)) throw new InvalidDataException("SHA-256 mismatch");
                old = MoveAside(exe);
                File.Move(next, exe);
                // keep the language and (test builds) the data folder / fake GitHub, so the new Hub is the same instance
                var keep = Environment.GetCommandLineArgs().Skip(1).Where(x => x.StartsWith("--lang=") || x.StartsWith("--root=") || x.StartsWith("--api="))
                    .Select(x => x.Contains(" ") ? "\"" + x + "\"" : x);
                Process.Start(new ProcessStartInfo(exe, string.Join(" ", new[] { "--updated" }.Concat(keep))) { UseShellExecute = true });
                Log.Write("hub: updated to " + f.Version);
                return true;
            }
            catch (Exception e)
            {
                Log.Write("hub: update failed: " + e);
                try { if (!File.Exists(exe) && old != null && File.Exists(old)) File.Move(old, exe); } catch { }
                return false;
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

        /// <summary>Removes what earlier updates left behind ("&lt;exe&gt;.old", "&lt;exe&gt;.old-&lt;n&gt;"); locked ones wait for the next start.</summary>
        public static void CleanUp()
        {
            try
            {
                string exe = Paths.Exe, dir = Path.GetDirectoryName(exe), name = Path.GetFileName(exe);
                foreach (var f in Directory.GetFiles(dir, name + ".old*")) TryDelete(f);
            }
            catch { }
        }
    }
}

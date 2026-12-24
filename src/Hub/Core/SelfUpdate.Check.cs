using System;
using System.Collections.Generic;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>Is there a newer Hub? Asks the latest release of the Hub's own repository (both systems; the file differs).</summary>
    public static partial class SelfUpdate
    {
        public sealed class Found
        {
            public string Version, Url, ShaUrl;
            /// <summary>Only the release notes are filled in (none when the version came from the release page).</summary>
            public ReleaseInfo Info = new ReleaseInfo();
        }

        /// <summary>The newer Hub, or null. The result says why there is none: Ok = this Hub is the latest one for this system.</summary>
        public static Found Check(string repo, out Releases.Result result)
        {
            var json = Net.Get(UpdateCheck.ApiBase.TrimEnd('/') + "/repos/" + repo + "/releases/latest", out int status);
            if (json == null)
            {
                if (status == 403 || status == 429) return FromTag(repo, out result);
                result = status == 0 ? Releases.Result.Offline : status == 404 ? Releases.Result.NotFound : Releases.Result.Failed;
                return null;
            }
            result = Releases.Result.Failed;
            try
            {
                var rel = UpdateCheck.ParseJson(json) as Dictionary<string, object>;
                var tag = rel?["tag_name"] as string;
                if (tag == null || (rel.TryGetValue("draft", out var d) && d is bool db && db)) return null;
#if MAC
                if (!MacPackages.IsVersion(tag)) return null;
#endif
                var f = new Found { Version = tag.TrimStart('v', 'V') };
                string file = Asset(f.Version);
                if (UpdateCheck.CompareVersions(f.Version, HubInfo.Version) <= 0) { result = Releases.Result.Ok; Log.Write("hub: " + HubInfo.Version + " is up to date"); return null; }
                if (rel.TryGetValue("assets", out var ao) && ao is List<object> assets)
                    foreach (var o in assets)
                        if (o is Dictionary<string, object> a && a.TryGetValue("name", out var n))
                        {
                            if (file.Equals(n as string, StringComparison.OrdinalIgnoreCase)) f.Url = a["browser_download_url"] as string;
                            if ((file + ".sha256").Equals(n as string, StringComparison.OrdinalIgnoreCase)) f.ShaUrl = a["browser_download_url"] as string;
                        }
                // a release for the other system, or one whose files are still being uploaded: nothing to take yet
                if (f.Url == null || f.ShaUrl == null) { result = Releases.Result.Ok; Log.Write("hub: release " + f.Version + " has no " + file); return null; }
                if (!UpdateCheck.BelongsToRepo(f.Url, repo) || !UpdateCheck.BelongsToRepo(f.ShaUrl, repo)) return null;
                Notes((rel.TryGetValue("body", out var b) ? b as string : null) ?? "", f.Info);
                result = Releases.Result.Ok;
                Log.Write("hub: update " + f.Version + " available");
                return f;
            }
            catch (Exception e) { Log.Write("hub: release check: " + e.Message); return null; }
        }

        /// <summary>English first, then a "## Türkçe" section (the same rule as in UpdateCheck.cs).</summary>
        static void Notes(string body, ReleaseInfo info)
        {
            const string heading = "## T\u00FCrk\u00E7e";
            int i = body.IndexOf(heading, StringComparison.Ordinal);
            info.NotesEn = i < 0 ? body : body.Substring(0, i);
            info.NotesTr = i < 0 ? "" : body.Substring(i + heading.Length);
        }

        /// <summary>API over its limit: the tag from the release page; the asset names are always built the same way.</summary>
        static Found FromTag(string repo, out Releases.Result result)
        {
            result = Releases.Result.RateLimited;
            var tag = Net.LatestTag(repo);
            if (tag == null) return null;
#if MAC
            if (!MacPackages.IsVersion(tag)) return null;
#endif
            var v = tag.TrimStart('v', 'V');
            result = Releases.Result.Ok;
            if (UpdateCheck.CompareVersions(v, HubInfo.Version) <= 0) return null;
            string b = UpdateCheck.DownloadBase.TrimEnd('/') + "/" + repo + "/releases/download/" + tag + "/";
            string file = Asset(v);
            if (!Net.Exists(b + file + ".sha256")) return null;   // a release for the other system only
            Log.Write("hub: update " + v + " available (release page)");
            return new Found { Version = v, Url = b + file, ShaUrl = b + file + ".sha256" };
        }
    }
}

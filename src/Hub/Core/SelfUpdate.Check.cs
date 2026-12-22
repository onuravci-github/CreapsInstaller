using System;
using System.Collections.Generic;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>Is there a newer Hub? Asks the latest release of the Hub's own repository (both systems; the file differs).</summary>
    public static partial class SelfUpdate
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
#if MAC
                if (!MacPackages.IsVersion(tag)) return null;
#endif
                var f = new Found { Version = tag.TrimStart('v', 'V') };
                string file = Asset(f.Version);
                if (UpdateCheck.CompareVersions(f.Version, HubInfo.Version) <= 0) return null;
                if (rel.TryGetValue("assets", out var ao) && ao is List<object> assets)
                    foreach (var o in assets)
                        if (o is Dictionary<string, object> a && a.TryGetValue("name", out var n))
                        {
                            if (file.Equals(n as string, StringComparison.OrdinalIgnoreCase)) f.Url = a["browser_download_url"] as string;
                            if ((file + ".sha256").Equals(n as string, StringComparison.OrdinalIgnoreCase)) f.ShaUrl = a["browser_download_url"] as string;
                        }
                if (f.Url == null || f.ShaUrl == null || !UpdateCheck.BelongsToRepo(f.Url, repo) || !UpdateCheck.BelongsToRepo(f.ShaUrl, repo)) return null;
                Log.Write("hub: update " + f.Version + " available");
                return f;
            }
            catch (Exception e) { Log.Write("hub: release check: " + e.Message); return null; }
        }

        /// <summary>API over its limit: the tag from the release page; the asset names are always built the same way.</summary>
        static Found FromTag(string repo)
        {
            var tag = Net.LatestTag(repo);
            if (tag == null) return null;
            var v = tag.TrimStart('v', 'V');
            if (UpdateCheck.CompareVersions(v, HubInfo.Version) <= 0) return null;
            string b = UpdateCheck.DownloadBase.TrimEnd('/') + "/" + repo + "/releases/download/" + tag + "/";
            string file = Asset(v);
#if MAC
            if (!MacPackages.IsVersion(tag)) return null;
            if (!Net.Exists(b + file + ".sha256")) return null;   // a release for Windows only
#endif
            Log.Write("hub: update " + v + " available (release page)");
            return new Found { Version = v, Url = b + file, ShaUrl = b + file + ".sha256" };
        }
    }
}

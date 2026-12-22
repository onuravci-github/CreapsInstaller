using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>The latest release of an app (GitHub), remembered on disk for when GitHub can't be reached.</summary>
    public sealed class ReleaseInfo
    {
        public string Version, NotesEn, NotesTr, SetupUrl, ShaUrl, SetupName;
        public long Size;
        public bool FromCache;

        public static ReleaseInfo From(UpdateInfo u) => new ReleaseInfo
        {
            Version = u.Version, NotesEn = u.NotesEnglish, NotesTr = u.NotesTurkish, SetupUrl = u.SetupUrl, ShaUrl = u.ShaUrl, SetupName = u.SetupName, Size = u.SetupSize,
        };

        /// <summary>Bullet points of the release notes in the current language ("- x" / "* x" lines; other lines as they are).</summary>
        public string[] Notes()
        {
            var text = L.Lang == "tr" && !string.IsNullOrWhiteSpace(NotesTr) ? NotesTr : NotesEn ?? "";
            return text.Replace("\r", "").Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && !l.StartsWith("#") && !l.StartsWith("<!--") && !l.StartsWith("---"))
                .Select(l => l.StartsWith("- ") || l.StartsWith("* ") ? l.Substring(2).Trim() : l)
                .Select(l => l.Replace("**", "").Replace("`", ""))
                .ToArray();
        }
    }

    public static class Releases
    {
        public enum Result { Ok, NotFound, Offline, RateLimited, Failed, OtherMac }
#if MAC
        /// <summary>repo → version of a release that only has the package for the other kind of Mac (result OtherMac).</summary>
        public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> OtherMac = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();
#endif

        static string CacheFile => Path.Combine(Paths.Cache, "releases.txt");
        static readonly object gate = new object();

        /// <summary>Asks GitHub (background thread). On failure the saved copy is returned, marked FromCache.</summary>
        public static ReleaseInfo Latest(string repo, string name, out Result result)
        {
#if MAC
            var u = MacPackages.CheckLatest(repo, name, out var other);   // the same releases, but their "-Mac-" packages
            if (other != null) { OtherMac[repo] = other; result = Result.OtherMac; Save(repo, null); return null; }
#else
            var u = UpdateCheck.CheckLatest(repo, name, "0");
#endif
            Log.Write("release: " + repo + " -> " + u.Status + " " + u.Version + " " + u.Message);
            switch (u.Status)
            {
                case UpdateStatus.Available:
                    result = Result.Ok;
                    var r = ReleaseInfo.From(u);
                    Save(repo, r);
                    return r;
                case UpdateStatus.NotFound: result = Result.NotFound; Save(repo, null); return null;
                case UpdateStatus.Offline: result = Result.Offline; break;
                case UpdateStatus.RateLimited:
                    result = Result.RateLimited;
                    var byTag = FromTag(repo, name, out bool otherMac);
                    if (otherMac) { result = Result.OtherMac; return null; }
                    if (byTag != null) { result = Result.Ok; return byTag; }
                    break;
                default: result = Result.Failed; break;
            }
            var c = Load(repo);
            if (c != null) c.FromCache = true;
            return c;
        }

        /// <summary>
        /// API over its limit: the version from the release page. A saved copy of the same version is used as it is (with
        /// notes and size); a newer one gets the usual "&lt;Name&gt;-&lt;version&gt;-Setup.exe" asset names, without notes.
        /// </summary>
        static ReleaseInfo FromTag(string repo, string name, out bool other)
        {
            other = false;
            var tag = Net.LatestTag(repo);
            if (tag == null) return null;
            var v = tag.TrimStart('v', 'V');
            var c = Load(repo);
            if (c != null && UpdateCheck.CompareVersions(c.Version, v) == 0) { Log.Write("release: " + repo + " -> " + v + " (release page, saved info)"); return c; }
            string b = UpdateCheck.DownloadBase.TrimEnd('/') + "/" + repo + "/releases/download/" + tag + "/";
#if MAC
            if (!MacPackages.IsVersion(tag)) return null;
            string setup = MacPackages.FileName(name, v);
            if (!Net.Exists(b + setup + ".sha256"))   // a release for Windows, or for the other kind of Mac, only
            {
                if (Net.Exists(b + MacPackages.OtherFileName(name, v) + ".sha256")) { OtherMac[repo] = v; other = true; }
                return null;
            }
#else
            string setup = name + "-" + v + "-Setup.exe";
#endif
            Log.Write("release: " + repo + " -> " + v + " (release page)");
            return new ReleaseInfo { Version = v, SetupName = setup, SetupUrl = b + setup, ShaUrl = b + setup + ".sha256", NotesEn = "", NotesTr = "" };
        }

        // Saved as one line per repo: repo \t version \t size \t setupName \t setupUrl \t shaUrl \t notesEn \t notesTr (notes base64).
        static void Save(string repo, ReleaseInfo r)
        {
            try
            {
                lock (gate)
                {
                    var lines = File.Exists(CacheFile) ? File.ReadAllLines(CacheFile, Encoding.UTF8).Where(l => !l.StartsWith(repo + "\t")).ToList() : new List<string>();
                    if (r != null)
                        lines.Add(string.Join("\t", repo, r.Version, r.Size.ToString(), r.SetupName, r.SetupUrl, r.ShaUrl, B64(r.NotesEn), B64(r.NotesTr)));
                    File.WriteAllLines(CacheFile, lines, new UTF8Encoding(false));
                }
            }
            catch (Exception e) { Log.Write("release cache: " + e.Message); }
        }

        static ReleaseInfo Load(string repo)
        {
            try
            {
                lock (gate)
                {
                    if (!File.Exists(CacheFile)) return null;
                    var p = File.ReadAllLines(CacheFile, Encoding.UTF8).FirstOrDefault(l => l.StartsWith(repo + "\t"))?.Split('\t');
                    if (p == null || p.Length < 8) return null;
#if MAC
                    if (!p[3].EndsWith("-Mac-" + MacPackages.Arch + ".zip", StringComparison.Ordinal)) return null;   // saved on another kind of Mac (moved user folder)
#endif
                    return new ReleaseInfo { Version = p[1], Size = long.TryParse(p[2], out var s) ? s : 0, SetupName = p[3], SetupUrl = p[4], ShaUrl = p[5], NotesEn = UnB64(p[6]), NotesTr = UnB64(p[7]) };
                }
            }
            catch { return null; }
        }

        static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? ""));
        static string UnB64(string s) { try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); } catch { return ""; } }
    }
}

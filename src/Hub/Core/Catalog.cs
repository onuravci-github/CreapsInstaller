using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Creaps.Updates;

namespace Creaps.Hub
{
    public sealed class CatalogFeature
    {
        public string Glyph;
        public Dictionary<string, string> Title = new Dictionary<string, string>(), Text = new Dictionary<string, string>();
    }

    public sealed class CatalogConflict
    {
        public string Process;
        public Dictionary<string, string> Message;
    }

    public sealed class CatalogApp
    {
        public string Id, Name, Repo, Branch = "main", Glow, Video;
        public Dictionary<string, string> Description, About;
        public List<CatalogFeature> Features = new List<CatalogFeature>();
        public Dictionary<string, List<string>> Screenshots = new Dictionary<string, List<string>>();
        public List<CatalogConflict> Conflicts = new List<CatalogConflict>();

        /// <summary>A file of the app's repository (raw.githubusercontent.com), or the value itself when it is a full URL.</summary>
        public string RawUrl(string path) =>
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? path : "https://raw.githubusercontent.com/" + Repo + "/" + Branch + "/" + path.TrimStart('/');
    }

    /// <summary>
    /// The list of apps (catalog.json in the CreapsInstaller repository). Read from GitHub at start-up and cached; the built-in
    /// copy is used until a download has succeeded once. A newer download takes effect at the next start.
    /// </summary>
    public sealed class Catalog
    {
        public const string Url = "https://raw.githubusercontent.com/onuravci-github/CreapsInstaller/main/catalog.json";
        public string HubRepo = "onuravci-github/CreapsInstaller";
        public Dictionary<string, string> Requires;
        public List<CatalogApp> Apps = new List<CatalogApp>();
        public string Source;

        static string CacheFile => Path.Combine(Paths.Cache, "catalog.json");

        public static Catalog Load(string overrideFile = null)
        {
            if (overrideFile != null) return Parse(File.ReadAllText(overrideFile, Encoding.UTF8), overrideFile);
            try
            {
                if (File.Exists(CacheFile))
                {
                    var c = Parse(File.ReadAllText(CacheFile, Encoding.UTF8), "cache");
                    if (c.Apps.Count > 0) return c;
                }
            }
            catch (Exception e) { Log.Write("catalog: cached copy unreadable: " + e.Message); }
            using (var s = typeof(Catalog).Assembly.GetManifestResourceStream("catalog.json"))
            using (var r = new StreamReader(s, Encoding.UTF8))
                return Parse(r.ReadToEnd(), "built-in");
        }

        /// <summary>Downloads the current catalog and caches it for the next start (background thread).</summary>
        /// <summary>Reads the catalog from GitHub and caches it. Returns it (null if it couldn't), so new apps can be shown at once.</summary>
        public static Catalog Refresh()
        {
#if MAC
            MacCatalog.Refresh();
#endif
            var text = Net.Get(Url, out int status, 10000);
            if (text == null) return null;
            try
            {
                var c = Parse(text, "github");
                if (c.Apps.Count == 0) return null;
                File.WriteAllText(CacheFile, text, new UTF8Encoding(false));
                Log.Write("catalog: cached " + c.Apps.Count + " apps from GitHub");
                return c;
            }
            catch (Exception e) { Log.Write("catalog: GitHub copy rejected: " + e.Message); return null; }
        }

        public static Catalog Parse(string json, string source)
        {
            var root = UpdateCheck.ParseJson(json) as Dictionary<string, object> ?? throw new InvalidDataException("not a JSON object");
            var c = new Catalog { Source = source, Requires = Dict(root, "requires") };
            if (root.TryGetValue("hub", out var h) && h is Dictionary<string, object> hub && Str(hub, "repo") != null) c.HubRepo = Str(hub, "repo");
            foreach (var o in List(root, "apps").OfType<Dictionary<string, object>>())
            {
                var a = new CatalogApp
                {
                    Id = Str(o, "id"), Name = Str(o, "name"), Repo = Str(o, "repo"), Branch = Str(o, "branch") ?? "main", Glow = Str(o, "glow") ?? "#6E8DFF",
                    Video = Str(o, "video"), Description = Dict(o, "description"), About = Dict(o, "about"),
                };
                if (string.IsNullOrEmpty(a.Name) || a.Repo == null || a.Repo.Count(ch => ch == '/') != 1) continue;
                if (string.IsNullOrEmpty(a.Id)) a.Id = "Creaps." + a.Name;
                foreach (var f in List(o, "features").OfType<Dictionary<string, object>>())
                {
                    var cf = new CatalogFeature { Glyph = Str(f, "glyph") ?? "\uE73E" };
                    foreach (var lang in new[] { "en", "tr" })
                        if (f.TryGetValue(lang, out var lo) && lo is Dictionary<string, object> ld) { cf.Title[lang] = Str(ld, "title"); cf.Text[lang] = Str(ld, "text"); }
                    a.Features.Add(cf);
                }
                if (o.TryGetValue("screenshots", out var so) && so is Dictionary<string, object> sd)
                    foreach (var kv in sd) a.Screenshots[kv.Key] = (kv.Value as List<object> ?? new List<object>()).OfType<string>().ToList();
                foreach (var co in List(o, "conflicts").OfType<Dictionary<string, object>>())
                    a.Conflicts.Add(new CatalogConflict { Process = Str(co, "process"), Message = Dict(co, "message") });
                c.Apps.Add(a);
            }
#if MAC
            MacCatalog.Apply(c);
#endif
            return c;
        }

        static string Str(Dictionary<string, object> o, string k) => o.TryGetValue(k, out var v) ? v as string : null;
        static List<object> List(Dictionary<string, object> o, string k) => o.TryGetValue(k, out var v) && v is List<object> l ? l : new List<object>();
        static Dictionary<string, string> Dict(Dictionary<string, object> o, string k)
        {
            var d = new Dictionary<string, string>();
            if (o.TryGetValue(k, out var v) && v is Dictionary<string, object> src) foreach (var kv in src) if (kv.Value is string s) d[kv.Key] = s;
            return d;
        }
    }
}

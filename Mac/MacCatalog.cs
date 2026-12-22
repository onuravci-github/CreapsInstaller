using System.Text;
using Creaps.Updates;

namespace Creaps.Hub;

/// <summary>
/// What differs on a Mac, laid over catalog.json: texts that name Windows things, the requirements, and (when an app has them)
/// Mac screenshots. It is a file of its own, Mac/catalog.mac.json, because every installed Windows Hub reads catalog.json live.
/// Read from GitHub like the catalog; the built-in copy is used until then.
/// </summary>
public static class MacCatalog
{
    public const string Url = "https://raw.githubusercontent.com/onuravci-github/CreapsInstaller/main/Mac/catalog.mac.json";
    static string CacheFile => Path.Combine(Paths.Cache, "catalog.mac.json");
    static Dictionary<string, object> current;

    static string BuiltIn()
    {
        using var r = new StreamReader(typeof(MacCatalog).Assembly.GetManifestResourceStream("catalog.mac.json"), Encoding.UTF8);
        return r.ReadToEnd();
    }

    static Dictionary<string, object> Current()
    {
        if (current != null) return current;
        try { if (File.Exists(CacheFile)) return current = Check(File.ReadAllText(CacheFile)); } catch (Exception e) { Log.Write("mac catalog: cached copy unreadable: " + e.Message); }
        return current = Check(BuiltIn());
    }

    static Dictionary<string, object> Check(string json) =>
        UpdateCheck.ParseJson(json) is Dictionary<string, object> d && d.GetValueOrDefault("apps") is Dictionary<string, object> ? d : throw new InvalidDataException("no apps");

    /// <summary>Background thread. A copy that can't be read is not kept.</summary>
    public static void Refresh()
    {
        var text = Net.Get(Url, out _, 10000);
        if (text == null) return;
        try { var d = Check(text); File.WriteAllText(CacheFile, text, new UTF8Encoding(false)); current = d; }
        catch (Exception e) { Log.Write("mac catalog: GitHub copy rejected: " + e.Message); }
    }

    public static void Apply(Catalog c)
    {
        // names and ids become folder names and are compared before anything is replaced or removed: nothing unusual gets in
        c.Apps.RemoveAll(a => !IsPlain(a.Name) || !a.Id.StartsWith("Creaps.", StringComparison.Ordinal) || !IsPlain(a.Id[7..]) || a.Id == "Creaps.Hub");
        var d = Current();
        c.Requires = Texts(d, "requires") ?? new();
        var apps = (Dictionary<string, object>)d["apps"];
        foreach (var a in c.Apps)
        {
            a.Conflicts.Clear();   // those in catalog.json are Windows programs
            if (apps.GetValueOrDefault(a.Id) is not Dictionary<string, object> o) continue;
            a.Description = Texts(o, "description") ?? a.Description;
            a.About = Texts(o, "about") ?? a.About;
            if (o.GetValueOrDefault("features") is List<object> features)
            {
                a.Features.Clear();
                foreach (var f in features.OfType<Dictionary<string, object>>())
                {
                    var cf = new CatalogFeature { Glyph = f.GetValueOrDefault("glyph") as string ?? "\uE73E" };
                    foreach (var lang in new[] { "en", "tr" })
                        if (f.GetValueOrDefault(lang) is Dictionary<string, object> t) { cf.Title[lang] = t.GetValueOrDefault("title") as string; cf.Text[lang] = t.GetValueOrDefault("text") as string; }
                    a.Features.Add(cf);
                }
            }
            if (o.GetValueOrDefault("screenshots") is Dictionary<string, object> shots)
            {
                a.Screenshots.Clear();
                foreach (var kv in shots) a.Screenshots[kv.Key] = (kv.Value as List<object> ?? new()).OfType<string>().ToList();
            }
        }
    }

    static bool IsPlain(string s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 40 && s.Trim() == s && s.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == ' ');

    static Dictionary<string, string> Texts(Dictionary<string, object> o, string k) =>
        o.GetValueOrDefault(k) is Dictionary<string, object> d ? d.Where(x => x.Value is string).ToDictionary(x => x.Key, x => (string)x.Value) : null;
}

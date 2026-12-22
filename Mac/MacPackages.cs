using System.Runtime.InteropServices;
using Creaps.Updates;

namespace Creaps.Hub;

/// <summary>
/// The Mac files of a release: "&lt;App&gt;-&lt;version&gt;-Mac-&lt;arm64|x64&gt;.zip" and its ".sha256" (made by each app's Mac/package.sh).
/// UpdateCheck.CheckLatest looks for the Windows Setup.exe, so the Mac Hub reads the release itself, with the same rules.
/// </summary>
public static class MacPackages
{
    /// <summary>The Mac's own processor: "arm64" on Apple Silicon (M1, M2…), "x64" on Intel. The user is never asked. (Tests set it.)</summary>
    public static string Arch { get => arch ??= Detect(Native.Sysctl, RuntimeInformation.ProcessArchitecture); set => arch = value; }
    static string arch;

    /// <summary>
    /// The machine decides, not how the Hub itself runs: the Intel version of the Hub works on Apple Silicon too (Rosetta), and
    /// then the process says "x64".
    /// </summary>
    public static string Detect(Func<string, int?> sysctl, Architecture process) =>
        process == Architecture.Arm64 || sysctl("hw.optional.arm64") == 1 || sysctl("sysctl.proc_translated") == 1 ? "arm64" : "x64";

    public static string FileName(string app, string version) => FileName(app, version, Arch);
    static string FileName(string app, string version, string kind) => app + "-" + version + "-Mac-" + kind + ".zip";
    /// <summary>The package for the other kind of Mac.</summary>
    public static string OtherFileName(string app, string version) => FileName(app, version, Arch == "arm64" ? "x64" : "arm64");

    /// <summary>The latest release; NotFound when there is none, or when it has no package for this Mac.</summary>
    /// <param name="otherKind">The release's version when it only has the package for the other processor; else null.</param>
    public static UpdateInfo CheckLatest(string repo, string app, out string otherKind)
    {
        otherKind = null;
        var json = Net.Get(UpdateCheck.ApiBase.TrimEnd('/') + "/repos/" + repo + "/releases/latest", out int status);
        if (json == null)
            return Fail(status == 404 ? UpdateStatus.NotFound : status is 403 or 429 ? UpdateStatus.RateLimited : status == 0 ? UpdateStatus.Offline : UpdateStatus.Failed, "HTTP " + status);
        try { return Read(json, repo, app, out otherKind); }
        catch (Exception e) { return Fail(UpdateStatus.Failed, "Bad answer from GitHub: " + e.Message); }
    }

    public static UpdateInfo Read(string json, string repo, string app, out string otherKind)
    {
        otherKind = null;
        if (UpdateCheck.ParseJson(json) is not Dictionary<string, object> rel) return Fail(UpdateStatus.Failed, "Not a JSON object");
        if (rel.GetValueOrDefault("draft") is true || rel.GetValueOrDefault("prerelease") is true) return Fail(UpdateStatus.NotFound, "Only a draft or pre-release exists.");
        if (rel.GetValueOrDefault("tag_name") is not string tag || !IsVersion(tag)) return Fail(UpdateStatus.Failed, "Unexpected tag");
        var info = new UpdateInfo { Version = tag[1..], Title = rel.GetValueOrDefault("name") as string };
        (info.NotesEnglish, info.NotesTurkish) = Notes(rel.GetValueOrDefault("body") as string ?? "");
        info.SetupName = FileName(app, info.Version);
        foreach (var a in (rel.GetValueOrDefault("assets") as List<object> ?? new()).OfType<Dictionary<string, object>>())
        {
            var name = a.GetValueOrDefault("name") as string; var url = a.GetValueOrDefault("browser_download_url") as string;
            if (string.Equals(name, info.SetupName, StringComparison.OrdinalIgnoreCase)) { info.SetupUrl = url; info.SetupSize = a.GetValueOrDefault("size") is double d ? (long)d : 0; }
            else if (string.Equals(name, info.SetupName + ".sha256", StringComparison.OrdinalIgnoreCase)) info.ShaUrl = url;
        }
        if (info.SetupUrl == null && (rel.GetValueOrDefault("assets") as List<object> ?? new()).OfType<Dictionary<string, object>>().Any(a => string.Equals(a.GetValueOrDefault("name") as string, OtherFileName(app, info.Version), StringComparison.OrdinalIgnoreCase)))
            otherKind = info.Version;
        if (info.SetupUrl == null || info.ShaUrl == null) return Fail(UpdateStatus.NotFound, "Release " + tag + " has no " + info.SetupName + (info.SetupUrl == null ? "" : ".sha256"));
        if (!UpdateCheck.BelongsToRepo(info.SetupUrl, repo) || !UpdateCheck.BelongsToRepo(info.ShaUrl, repo)) return Fail(UpdateStatus.Failed, "Asset URL is not a release download of " + repo + ".");
        info.Status = UpdateStatus.Available; info.Message = "Mac package found.";
        return info;
    }

    /// <summary>"v1.2.3": the version becomes part of file names, so nothing else is accepted.</summary>
    public static bool IsVersion(string tag) => tag.Length is > 1 and < 40 && tag[0] == 'v' && char.IsAsciiDigit(tag[1]) && tag.Skip(1).All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-') && !tag.Contains("..");

    static (string en, string tr) Notes(string body)
    {
        body = body.Replace("\r\n", "\n");
        const string heading = "## T\u00FCrk\u00E7e";
        int i = body.IndexOf(heading, StringComparison.Ordinal);
        return i < 0 ? (body.Trim(), null) : (body[..i].Trim(), body[(i + heading.Length)..].Trim());
    }

    static UpdateInfo Fail(UpdateStatus s, string message) => new() { Status = s, Message = message };
}

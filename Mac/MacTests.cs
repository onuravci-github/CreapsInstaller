#if LOCAL_TESTS
using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Creaps.Updates;

namespace Creaps.Hub;

/// <summary>
/// Self-tests of the Mac Hub (built only with -p:SelfTest=true, never into a release); they run on Windows (preview) and on a real Mac.
///   --enginetest=folder   release check, packages, install, update, rollback, remove: fake GitHub, fake apps, sandbox folders
///   --shots=folder        opens every screen with made-up versions and saves pictures (CREAPS_LANG=en|tr, CREAPS_DATA_DIR)
///   --livetest=folder --testapp=folder   Mac only: quarantine mark, Gatekeeper's answer, signature, closing and reopening a real app, Trash.
///                         testapp: this test build published as one file, as package.sh does (the app that gets installed, closed, replaced)
///   --paneltest           Mac only, needs a desktop: a click on the menu bar icon opens the panel; the red badges in the menu bar and the Dock
///   --selfupdatetest=folder --testapp=folder --nextapp=folder   build machines only (it uses ~/Applications): a real Hub replaces itself
///                         with the version a fake GitHub offers. nextapp: the same test build, published as 99.0.0
/// </summary>
static class MacTests
{
    static int fail, ok;
    static void Check(string name, bool good, object info = null) { if (good) ok++; else fail++; Console.WriteLine((good ? "PASS  " : "FAIL  ") + name + (info == null ? "" : "  [" + info + "]")); }

    public static bool TryRun(string[] args, out int code)
    {
        code = 0; string V(string k) => args.FirstOrDefault(a => a.StartsWith(k))?[k.Length..];
        if (args.Contains("--paneltest")) { code = PanelTest(); return true; }
        Action<string> run = null; string dir = null;
        if ((dir = V("--enginetest=")) != null) run = Engine; else if ((dir = V("--shots=")) != null) run = Shots; else if ((dir = V("--selfupdatetest=")) != null) run = d => SelfUpdateLive(d, V("--testapp="), V("--nextapp=")); else if ((dir = V("--livetest=")) != null) run = d => LiveWithLoop(d, V("--testapp="));
        if (run == null) return false;
        Console.OutputEncoding = Encoding.UTF8;
        if (Environment.GetEnvironmentVariable("CREAPS_DATA_DIR") is not { Length: > 0 }) { Console.WriteLine("Set CREAPS_DATA_DIR to a test folder first."); code = 2; return true; }
        dir = Path.GetFullPath(dir);
        try { run(dir); } catch (Exception x) { Check("no exception", false, x); }
        Console.WriteLine($"{ok} passed, {fail} failed"); code = fail == 0 ? 0 : 1;
        return true;
    }

    // ---------- a fake GitHub ----------

    sealed class FakeGitHub : IDisposable
    {
        readonly HttpListener listener = new();
        public readonly string Base;
        /// <summary>repo → release JSON ("{BASE}" becomes the address); path → file</summary>
        public readonly Dictionary<string, string> Releases = new(), Tags = new(); public readonly Dictionary<string, byte[]> Files = new();
        public int ApiStatus = 200, Requests; public int ChunkDelay; public volatile bool Stall;

        public FakeGitHub()
        {
            for (int port = Random.Shared.Next(50000, 60000); ; port++)
                try { listener.Prefixes.Clear(); Base = "http://localhost:" + port; listener.Prefixes.Add(Base + "/"); listener.Start(); break; } catch (HttpListenerException) when (port < 65000) { }
            Task.Run(async () => { while (listener.IsListening) { try { var c = await listener.GetContextAsync(); _ = Task.Run(() => Answer(c)); } catch { return; } } });
            UpdateCheck.ApiBase = UpdateCheck.DownloadBase = Base;
        }

        void Answer(HttpListenerContext c)
        {
            Interlocked.Increment(ref Requests);
            try
            {
                var path = c.Request.Url.AbsolutePath; var r = c.Response; byte[] body = null;
                if (path.StartsWith("/repos/"))
                {
                    var repo = path["/repos/".Length..].Replace("/releases/latest", "");
                    if (ApiStatus != 200) r.StatusCode = ApiStatus;
                    else if (Releases.TryGetValue(repo, out var json)) body = Encoding.UTF8.GetBytes(json.Replace("{BASE}", Base)); else r.StatusCode = 404;
                }
                else if (path.EndsWith("/releases/latest") && Tags.TryGetValue(path[1..^"/releases/latest".Length], out var tag)) { r.StatusCode = 302; r.Headers["Location"] = Base + path[..^"latest".Length] + "tag/" + tag; }
                else if (!Files.TryGetValue(path, out body)) r.StatusCode = 404;
                if (body != null)
                {
                    r.ContentLength64 = body.Length;
                    if (c.Request.HttpMethod != "HEAD")
                        for (int i = 0; i < body.Length; i += 65536) { r.OutputStream.Write(body, i, Math.Min(65536, body.Length - i)); if (ChunkDelay > 0) Thread.Sleep(ChunkDelay); for (int w = 0; Stall && i == 0 && body.Length > 65536 && w < 200; w++) { if (w == 0) r.OutputStream.Flush(); Thread.Sleep(100); } }
                }
                r.Close();
            }
            catch { }
        }

        public void Publish(string repo, string app, string version, byte[] zip, string sha = null, bool mac = true)
        {
            string d = "/" + repo + "/releases/download/v" + version + "/", f = MacPackages.FileName(app, version);
            Tags[repo] = "v" + version;
            var assets = new List<string> { Asset(repo, version, app + "-" + version + "-Setup.exe", 5), Asset(repo, version, app + "-" + version + "-Setup.exe.sha256", 5) };
            if (mac)
            {
                Files[d + f] = zip; Files[d + f + ".sha256"] = Encoding.ASCII.GetBytes((sha ?? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(zip)).ToLowerInvariant()) + "  " + f + "\n");
                assets.Add(Asset(repo, version, f, zip.Length)); assets.Add(Asset(repo, version, f + ".sha256", 90));
            }
            Releases[repo] = Json(version, string.Join(",", assets));
        }

        public static string Asset(string repo, string version, string name, long size, string url = null) =>
            "{\"name\":\"" + name + "\",\"size\":" + size + ",\"browser_download_url\":\"" + (url ?? "{BASE}/" + repo + "/releases/download/v" + version + "/" + name) + "\"}";
        public static string Json(string version, string assets, string extra = "") =>
            "{\"tag_name\":\"v" + version + "\",\"name\":\"x\",\"draft\":false,\"prerelease\":false,\"body\":\"## What's new\\n- First\\n- Second\\n\\n## T\u00FCrk\u00E7e\\n- Birinci\"" + extra + ",\"assets\":[" + assets + "]}";
        public void Dispose() { listener.Stop(); listener.Close(); }
    }

    // ---------- fake apps ----------

    static readonly bool Mac = OperatingSystem.IsMacOS();

    static string Plist(string id, string version, string exe, string min = "13.0") => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict><key>CFBundleIdentifier</key><string>{id}</string><key>CFBundleExecutable</key><string>{exe}</string><key>CFBundlePackageType</key><string>APPL</string>
        <key>NSHighResolutionCapable</key><true/><key>CFBundleShortVersionString</key><string>{version}</string><key>LSMinimumSystemVersion</key><string>{min}</string></dict></plist>
        """;

    static string MakeApp(string folder, string name, string id, string version, string min = "13.0")
    {
        var app = Path.Combine(folder, name + ".app"); var exe = name.Replace(" ", "");
        Directory.CreateDirectory(Path.Combine(app, "Contents", "MacOS")); Directory.CreateDirectory(Path.Combine(app, "Contents", "Resources"));
        File.WriteAllText(Path.Combine(app, "Contents", "Info.plist"), Plist(id, version, exe, min));
        File.WriteAllText(Path.Combine(app, "Contents", "MacOS", exe), "#!/bin/sh\necho " + version + "\n"); File.WriteAllText(Path.Combine(app, "Contents", "Resources", "Şekil.txt"), version);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(Path.Combine(app, "Contents", "MacOS", exe), (UnixFileMode)0b111_101_101);
        if (Mac) Sign(app);
        return app;
    }

    static void Sign(string app) { var (x, o) = Sys.Tool("/usr/bin/codesign", 60_000, "--force", "-s", "-", app); if (x != 0) throw new InvalidOperationException("codesign: " + o); }

    static byte[] Zip(string app)
    {
        var f = app + "." + Guid.NewGuid().ToString("N")[..6] + ".zip";
        if (Mac) { var (x, o) = Sys.Tool("/usr/bin/ditto", 60_000, "-c", "-k", "--keepParent", app, f); if (x != 0) throw new InvalidOperationException(o); }
        else ZipFile.CreateFromDirectory(app, f, CompressionLevel.Fastest, true);
        var b = File.ReadAllBytes(f); File.Delete(f); return b;
    }

    static int made;
    static byte[] Package(string box, string name, string id, string version, Action<string> change = null, string min = "13.0")
    {
        var d = Path.Combine(box, "make", (++made).ToString()); var app = MakeApp(d, name, id, version, min); change?.Invoke(app); return Zip(app);
    }

    static string VersionAt(string dir, string name) => AppBundle.Read(Path.Combine(dir, name + ".app"))?.Version;

    // ---------- engine ----------

    static void Headless() => AppBuilder.Configure<App>().WithHubFont().UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).SetupWithoutStarting();

    /// <summary>Runs the app's real message loop (timers included) for a while, or until the condition holds.</summary>
    static bool Pump(double seconds, Func<bool> until = null)
    {
        var frame = new DispatcherFrame(); var end = DateTime.UtcNow.AddSeconds(seconds); bool met = false;
        var t = new DispatcherTimer(TimeSpan.FromMilliseconds(15), DispatcherPriority.Normal, (_, _) => { AvaloniaHeadlessPlatform.ForceRenderTimerTick(); met = until?.Invoke() == true; if (DateTime.UtcNow > end || met) frame.Continue = false; });
        t.Start(); Dispatcher.UIThread.PushFrame(frame); t.Stop(); return met;
    }

    static string Fails(Action a) { try { a(); return "no error"; } catch (InstallException e) { return e.Key; } }

    static void Sandbox(string box)
    {
        if (Directory.Exists(box) && Directory.EnumerateFileSystemEntries(box).Any()) throw new InvalidOperationException("The sandbox must be new or empty: " + box);
        string apps = Path.Combine(box, "Applications");
        Directory.CreateDirectory(apps);
        Sys.AppFolders = new[] { apps, Path.Combine(box, "home", "Applications") }; Sys.Library = Path.Combine(box, "home", "Library"); Sys.TestTrash = Path.Combine(box, "Trash");
        Sys.TestNeedsApproval = _ => false; Sys.TestOpen = _ => true;
    }

    static void Engine(string box)
    {
        Sandbox(box); L.Lang = "en";
        string apps = Sys.AppFolders[0];

        // releases
        string file = MacPackages.FileName("Tidy", "1.2.3"), other = file.Replace("-" + MacPackages.Arch + ".", MacPackages.Arch == "x64" ? "-arm64." : "-x64.");
        const string R = "creaps-test/tidy";
        using var gh = new FakeGitHub();
        string A(string n, string url = null) => FakeGitHub.Asset(R, "1.2.3", n, 1000, url).Replace("{BASE}", gh.Base);
        string otherKind = null; UpdateInfo Read(string json) => MacPackages.Read(json.Replace("{BASE}", gh.Base), R, "Tidy", out otherKind);
        var good = Read(FakeGitHub.Json("1.2.3", A(file) + "," + A(file + ".sha256")));
        Check("release: Mac package found, with size and notes", good.Status == UpdateStatus.Available && good.SetupName == file && good.SetupSize == 1000 && good.NotesEnglish.Contains("First") && good.NotesTurkish == "- Birinci", good.Message);
        Check("release: Windows only", Read(FakeGitHub.Json("1.2.3", A("Tidy-1.2.3-Setup.exe") + "," + A("Tidy-1.2.3-Setup.exe.sha256"))).Status == UpdateStatus.NotFound);
        Check("release: only the other processor: not taken, but noticed", Read(FakeGitHub.Json("1.2.3", A(other) + "," + A(other + ".sha256"))).Status == UpdateStatus.NotFound && otherKind == "1.2.3");
        Read(FakeGitHub.Json("1.2.3", A("Tidy-1.2.3-Setup.exe"))); Check("release: Windows only is not \"other Mac\"", otherKind == null);

        // which Mac is this? (made-up machines)
        System.Runtime.InteropServices.Architecture Arm = System.Runtime.InteropServices.Architecture.Arm64, X64 = System.Runtime.InteropServices.Architecture.X64;
        Check("machine: Apple Silicon", MacPackages.Detect(n => n == "hw.optional.arm64" ? 1 : n == "sysctl.proc_translated" ? 0 : null, Arm) == "arm64");
        Check("machine: Apple Silicon, the Hub itself is the Intel version", MacPackages.Detect(n => n == "hw.optional.arm64" ? 1 : n == "sysctl.proc_translated" ? 1 : null, X64) == "arm64");
        Check("machine: the same, only the translation is known", MacPackages.Detect(n => n == "sysctl.proc_translated" ? 1 : null, X64) == "arm64");
        Check("machine: Intel", MacPackages.Detect(n => null, X64) == "x64" && MacPackages.Detect(n => 0, X64) == "x64");
        Check("release: without its fingerprint", Read(FakeGitHub.Json("1.2.3", A(file))).Status == UpdateStatus.NotFound);
        Check("release: file from another address is refused", Read(FakeGitHub.Json("1.2.3", A(file, "https://example.com/x.zip") + "," + A(file + ".sha256"))).Status == UpdateStatus.Failed);
        foreach (var tag in new[] { "../../x", "1/2", "1..2", "", "x1" }) Check("release: strange version refused: " + tag, Read(FakeGitHub.Json(tag, "")).Status == UpdateStatus.Failed);

        // catalog
        var cat = Catalog.Load();
        Check("catalog: all 8 apps", cat.Apps.Count == 8, string.Join(", ", cat.Apps.Select(a => a.Name)));
        foreach (var a in cat.Apps)
            foreach (var lang in new[] { "en", "tr" })
            {
                var texts = new[] { a.Description[lang], a.About[lang] }.Concat(a.Features.SelectMany(f => new[] { f.Title[lang], f.Text[lang] })).ToList();
                Check($"catalog: {a.Name} {lang}: complete, no Windows words", texts.All(t => !string.IsNullOrWhiteSpace(t)) && (a.Name == "Bridge" || !texts.Any(t => System.Text.RegularExpressions.Regex.IsMatch(t, @"Windows|Explorer|Gezgin|\btray\b|[Tt]epsi|Alt\+|\bPC\b|NVIDIA"))), texts.FirstOrDefault(t => t.Contains("PC")));
            }
        Check("catalog: every icon is drawn", cat.Apps.SelectMany(a => a.Features).All(f => GlyphIcon.Known(f.Glyph)));
        Check("catalog: Mac requirements, no Windows conflicts", cat.Requires["en"].StartsWith("macOS") && cat.Apps.All(a => a.Conflicts.Count == 0));
        var evil = Catalog.Parse("{\"apps\":[" + string.Join(",", new[] { ("Creaps.../../x", "x"), ("com.apple.Safari", "Safari"), ("Creaps.Hub", "Hub"), ("Creaps.Ok", "../Ok"), ("Creaps.Fine", "Fine"), ("Creaps.", "E") }.Select(x => $"{{\"id\":\"{x.Item1}\",\"name\":\"{x.Item2}\",\"repo\":\"a/b\"}}")) + "]}", "test");
        Check("catalog: ids and names that could leave their folder are dropped", evil.Apps.Count == 1 && evil.Apps[0].Name == "Fine", string.Join(", ", evil.Apps.Select(a => a.Id)));

        // running apps
        var ps = "  1 /sbin/launchd\n 812 /Applications/Tidy.app/Contents/MacOS/Tidy --tray\n  90 /Applications/Tidy.app.old/Contents/MacOS/Tidy\n 813 /Applications/Tidy.app/Contents/MacOS/ffmpeg -i /a b\n 77 vi /Applications/Tidy.app/Contents/Info.plist\n";
        var run = Restart.Parse(ps, "/Applications/Tidy.app");
        Check("processes: only those of the package, with arguments", run.Count == 2 && run[0].Pid == 812 && run[0].Args == "--tray" && run[1].Pid == 813, run.Count);
        Check("processes: a name with a space", Restart.Parse("5 /Applications/Creaps Hub.app/Contents/MacOS/CreapsHub --minimized", "/Applications/Creaps Hub.app")[0].Args == "--minimized");
        Check("quarantine mark: flags are read", Sys.TryFlags("0181;65a1b2c3;Creaps Hub;X", out int fl) && fl == 0x181 && Sys.TryFlags("01c1;0;x;", out fl) && (fl & 0x40) != 0);

        // packages
        string ZipFileOf(byte[] b) { var f = Path.Combine(box, "dl", (++made).ToString(), "p.zip"); Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllBytes(f, b); return f; }
        MacInstaller.Staged Stage(byte[] b, string v = "1.0.0", string dir = null) => MacInstaller.Stage(ZipFileOf(b), "Creaps.Tidy", "Tidy", v, dir);
        byte[] v1 = Package(box, "Tidy", "Creaps.Tidy", "1.0.0"), v2 = Package(box, "Tidy", "Creaps.Tidy", "2.0.0");
        bool Clean() => Directory.GetFileSystemEntries(apps, ".*").Length == 0;
        Check("package: another app's id", Fails(() => Stage(Package(box, "Tidy", "Creaps.Bridge", "1.0.0"))) == "err.package");
        Check("package: another version", Fails(() => Stage(v2)) == "err.package");
        Check("package: another name", Fails(() => Stage(Package(box, "Tidy 2", "Creaps.Tidy", "1.0.0"))) == "err.package");
        Check("package: not a zip", Fails(() => Stage(Encoding.ASCII.GetBytes("hello"))) == "err.package");
        Check("package: no program inside", Fails(() => Stage(Package(box, "Tidy", "Creaps.Tidy", "1.0.0", a => File.Delete(Path.Combine(a, "Contents", "MacOS", "Tidy"))))) == "err.package");
        Check("package: a program outside the package", Fails(() => Stage(Package(box, "Tidy", "Creaps.Tidy", "1.0.0", a => File.WriteAllText(Path.Combine(a, "Contents", "Info.plist"), Plist("Creaps.Tidy", "1.0.0", "../../x"))))) == "err.package");
        if (Mac)
        {
            Check("package: changed after signing", Fails(() => Stage(Package(box, "Tidy", "Creaps.Tidy", "1.0.0", a => File.AppendAllText(Path.Combine(a, "Contents", "Resources", "Şekil.txt"), "x")))) == "err.package");
            Check("package: needs a newer macOS", Fails(() => Stage(Package(box, "Tidy", "Creaps.Tidy", "1.0.0", min: "99.0"))) == "err.system");
        }
        Check("package: nothing was installed or left behind", Clean() && Directory.GetFileSystemEntries(apps).Length == 0);

        // in place, replaced, put back
        MacInstaller.Swap(Stage(v1), "Creaps.Tidy");
        Check("install: in Applications", VersionAt(apps, "Tidy") == "1.0.0" && InstalledInfo.Find("Creaps.Tidy")?.Version == "1.0.0" && Clean());
        File.WriteAllText(Path.Combine(apps, "Tidy.app", "Contents", "old-only.txt"), "x");
        MacInstaller.Swap(Stage(v2, "2.0.0", apps), "Creaps.Tidy");
        Check("update: new version, nothing of the old one left", VersionAt(apps, "Tidy") == "2.0.0" && !File.Exists(Path.Combine(apps, "Tidy.app", "Contents", "old-only.txt")) && Clean());
        MacInstaller.FailAt = "swap";
        Check("update: fails in the middle", Fails(() => MacInstaller.Swap(Stage(v1, "1.0.0", apps), "Creaps.Tidy")) == "err.replace"); MacInstaller.FailAt = null;
        Check("update: the old version is back", VersionAt(apps, "Tidy") == "2.0.0" && Clean());
        var left = Path.Combine(apps, ".creaps-hub-dead0001"); Directory.CreateDirectory(Path.Combine(left, "old")); Directory.CreateDirectory(Path.Combine(left, "new")); Directory.Move(Path.Combine(apps, "Tidy.app"), Path.Combine(left, "old", "Tidy.app"));
        MacInstaller.Recover(); Check("recover: a folder of a running install is left alone", Directory.Exists(left));
        if (!Mac) { Directory.SetCreationTimeUtc(left, DateTime.UtcNow.AddHours(-1)); MacInstaller.Recover(); Check("recover: after a power cut the old version comes back", VersionAt(apps, "Tidy") == "2.0.0" && Clean()); }
        else { Directory.Move(Path.Combine(left, "old", "Tidy.app"), Path.Combine(apps, "Tidy.app")); Directory.Delete(left, true); }
        if (!Mac)
        {
            // the new version was in place, only the old one's rubbish was left: it never comes back, also when the app was removed since
            Directory.CreateDirectory(Path.Combine(left, "done")); MakeApp(Path.Combine(left, "done"), "Tidy", "Creaps.Tidy", "1.0.0"); Directory.Move(Path.Combine(apps, "Tidy.app"), Path.Combine(box, "aside")); Directory.SetCreationTimeUtc(left, DateTime.UtcNow.AddHours(-1));
            MacInstaller.Recover(); Check("recover: rubbish goes, a removed app stays removed", VersionAt(apps, "Tidy") == null && Clean()); Directory.Move(Path.Combine(box, "aside"), Path.Combine(apps, "Tidy.app"));
        }
        Directory.Delete(Path.Combine(apps, "Tidy.app"), true); MakeApp(apps, "Tidy", "com.other.Tidy", "9.0");
        Check("another maker's app with the same name is not touched", Fails(() => Stage(v1)) == "err.taken" && VersionAt(apps, "Tidy") == "9.0" && InstalledInfo.Find("Creaps.Tidy") == null && Clean());
        Directory.Delete(Path.Combine(apps, "Tidy.app"), true);
        var normal = Sys.AppFolders; File.WriteAllText(Path.Combine(box, "file"), ""); Sys.AppFolders = new[] { Path.Combine(box, "file"), normal[1] };
        MacInstaller.Swap(Stage(v1), "Creaps.Tidy"); Check("no rights in Applications: the user's own Applications folder", VersionAt(normal[1], "Tidy") == "1.0.0");
        Sys.AppFolders = normal; Check("an app in a folder of another user: no second copy", Fails(() => Stage(v1, "1.0.0", Path.Combine(box, "file"))) == "err.folderOther"); MakeApp(apps, "Tidy", "Creaps.Tidy", "0.9"); Check("two copies: the newer one counts", InstalledInfo.Find("Creaps.Tidy").Version == "1.0.0");
        foreach (var d in normal) Directory.Delete(Path.Combine(d, "Tidy.app"), true);
        if (Environment.GetEnvironmentVariable("CREAPS_SH") is { Length: > 0 } || Mac) UpdateScript(box);

        // the whole way, through the Hub's own list
        Headless();
        HubModel Model(params string[] names) => new(Catalog.Parse("{\"apps\":[" + string.Join(",", names.Select(n => $"{{\"id\":\"Creaps.{n}\",\"name\":\"{n}\",\"repo\":\"creaps-test/{n.ToLowerInvariant()}\",\"description\":{{\"en\":\"Test\"}}}}")) + "]}", "test"));
        void Refresh(HubModel m) { m.RefreshInstalled(); m.CheckReleases(); Check("  check finished", Pump(20, () => !m.Checking)); }
        bool Done(HubModel m) => Pump(60, () => !m.IsBusy && !m.IsInstallingNow);
        gh.Publish("creaps-test/one", "One", "1.0.0", Package(box, "One", "Creaps.One", "1.0.0")); gh.Publish("creaps-test/two", "Two", "0.1.0", Package(box, "Two", "Creaps.Two", "0.1.0")); gh.Publish("creaps-test/win", "Win", "1.0.0", null, mac: false);
        var m = Model("One", "Two", "Win", "None"); AppItem one = m.Apps[0], two = m.Apps[1], win = m.Apps[2], none = m.Apps[3];
        Check("before the first check: no claim", win.StatusText == "Checking…" && !win.CanAct);
        Refresh(m);
        Check("not on Mac yet: said so, no button", win.StatusText == "Not on Mac yet" && !win.CanAct && !win.ShowActions && !win.ActionEnabled && none.StatusText == "Not on Mac yet" && !none.CanAct, win.StatusText);
        Check("ready to install", one.ActionText == "Install" && one.CanAct && one.Notes.SequenceEqual(new[] { "First", "Second" }) && m.CanInstallAll);
        m.InstallAllCommand.Execute(null); Check("install all: finished", Done(m));
        Check("install all: both in place, the others not", VersionAt(apps, "One") == "1.0.0" && VersionAt(apps, "Two") == "0.1.0" && Directory.GetFileSystemEntries(apps).Length == 2, one.StatusText);
        Check("install all: message and Open", one.StatusText == "Installed." && one.ActionText == "Open" && !m.CanInstallAll && m.InstalledApps.Count == 2);
        Check("downloads are cleaned up", Directory.GetFileSystemEntries(Paths.Downloads).Length == 0);

        // update while it runs
        var log = new List<string>(); var open = new Dictionary<string, List<Restart.Running>>(); bool stubborn = false;
        Restart.TestList = b => { lock (open) return open.TryGetValue(b, out var l) ? l.ToList() : new(); };
        Restart.TestQuit = r => { lock (open) { log.Add("quit " + r.Pid + " at " + VersionAt(apps, "One")); if (!stubborn) open.Clear(); } };
        void Start() { lock (open) open[Path.Combine(apps, "One.app")] = new() { new Restart.Running { Pid = 42, Exe = Path.Combine(apps, "One.app") + "/Contents/MacOS/One", Args = "--tray" } }; }
        gh.Publish("creaps-test/one", "One", "1.1.0", Package(box, "One", "Creaps.One", "1.1.0")); Refresh(m); Start();
        Check("update offered", one.HasUpdate && one.BadgeText == "1.1.0 ready" && m.HasUpdates && one.ActionText == "Update");
        m.UpdateAllCommand.Execute(null); Done(m); m.Relaunching.Wait();
        Check("update: closed first, then replaced", log.SequenceEqual(new[] { "quit 42 at 1.0.0" }) && VersionAt(apps, "One") == "1.1.0" && one.StatusText == "Updated to 1.1.0.", one.StatusText + " | " + string.Join(", ", log));

        // approval by macOS
        Sys.TestNeedsApproval = _ => true; gh.Publish("creaps-test/one", "One", "1.2.0", Package(box, "One", "Creaps.One", "1.2.0")); Refresh(m); Start(); m.Action(one); Done(m);
        Check("update that macOS will ask about: not reopened by itself, said so", one.StatusText.Contains("Click Open to allow") && m.HasNotice, one.StatusText);
        m.Open(one); Check("Open explains first", m.Dialog != null && m.Dialog.Steps.Length == 3 && m.Dialog.Buttons.Count == 3); Start();
        Check("once it runs the explanation goes away and doesn't come back", Pump(20, () => m.Dialog == null) && HubSettings.Current.Allowed.Any(x => x.StartsWith("Creaps.One 1.2.0"))); m.Open(one); Check("Open is direct from now on", m.Dialog == null); Sys.TestNeedsApproval = _ => false; lock (open) open.Clear();

        // things that go wrong
        void Bad(string name, Action set, string text, Func<bool> also = null) { set(); Refresh(m); m.Action(one); Done(m); Check(name, one.StatusText == text && one.StatusIsError && VersionAt(apps, "One") == "1.2.0" && Clean() && Directory.GetFileSystemEntries(Paths.Downloads).Length == 0 && also?.Invoke() != false, one.StatusText); }
        var v13 = Package(box, "One", "Creaps.One", "1.3.0");
        Bad("damaged download is refused", () => gh.Publish("creaps-test/one", "One", "1.3.0", v13, new string('0', 64)), L.Get("err.hash"));
        Bad("fingerprint right, but another app inside", () => gh.Publish("creaps-test/one", "One", "1.3.0", Package(box, "One", "Creaps.Two", "1.3.0")), L.Get("err.package"));
        MacInstaller.FailAt = "swap"; Bad("can't be replaced: old version stays", () => gh.Publish("creaps-test/one", "One", "1.3.0", v13), L.Get("err.replace")); MacInstaller.FailAt = null;
        gh.Files.Remove("/creaps-test/one/releases/download/v1.3.0/" + MacPackages.FileName("One", "1.3.0")); Bad("file missing on the server", () => { }, L.Get("err.download"));
        gh.Publish("creaps-test/one", "One", "1.3.0", v13); stubborn = true; Start(); closeSeconds = 2; Bad("an app that doesn't close is never forced", () => { }, L.Get("err.stillOpen"), () => Restart.TestList(Path.Combine(apps, "One.app")).Count == 1); stubborn = false; lock (open) open.Clear();

        // cancel
        gh.Publish("creaps-test/one", "One", "1.4.0", Package(box, "One", "Creaps.One", "1.4.0", a => File.WriteAllBytes(Path.Combine(a, "Contents", "Resources", "big.bin"), Noise(6 << 20)))); gh.ChunkDelay = 30; Refresh(m); m.Action(one);
        Pump(10, () => one.Phase == Phase.Downloading && one.Progress > 0.02); Check("progress while downloading", one.StatusText.StartsWith("Downloading") && one.CanCancel && one.IsInstalling, one.StatusText); m.Cancel(one); Done(m); gh.ChunkDelay = 0;
        Check("cancelled: as before", one.StatusText == "Cancelled." && !one.StatusIsError && VersionAt(apps, "One") == "1.2.0" && Directory.GetFileSystemEntries(Paths.Downloads).Length == 0, one.StatusText);

        Kinds(box, gh, Refresh, Done, Model);

        // GitHub's limit, no connection
        gh.ApiStatus = 403; var again = Model("One", "Two", "Win"); Refresh(again);
        Check("API limit: version from the release page", again.Apps[0].Release?.Version == "1.4.0" && again.Apps[0].HasUpdate, again.Apps[0].Release?.Version); Check("API limit: Windows-only release is not offered", again.Apps[2].Release == null && !again.Apps[2].CanAct); gh.ApiStatus = 200;
        UpdateCheck.ApiBase = UpdateCheck.DownloadBase = "http://localhost:1"; var off = Model("One", "Win"); Refresh(off); Check("offline: saved information", off.Apps[0].Release?.FromCache == true && off.Summary.Contains("offline"), off.Summary); Check("offline: nothing is claimed about an unknown app", off.Apps[1].StatusText == L.Get("check.unknown"), off.Apps[1].StatusText); UpdateCheck.ApiBase = UpdateCheck.DownloadBase = gh.Base;

        // a server that stops answering in the middle
        int limit = UpdateCheck.TimeoutMs; UpdateCheck.TimeoutMs = 700; gh.Stall = true; refreshAgain(); var sw = Stopwatch.StartNew(); m.Action(one); bool ended = Pump(25, () => !m.IsBusy); gh.Stall = false; UpdateCheck.TimeoutMs = limit;
        Check("a download that stops moving ends by itself", ended && one.StatusIsError && VersionAt(apps, "One") == "1.2.0", one.StatusText + " after " + sw.ElapsedMilliseconds + " ms");
        void refreshAgain() { gh.Stall = false; Refresh(m); gh.Stall = true; }

        // one Hub at a time
        int shown = 0; var lockDir = Path.Combine(box, "single"); using (var first = Single.Take(lockDir, () => Interlocked.Increment(ref shown)))
        { Thread.Sleep(300); var second = Single.Take(lockDir, () => { }); Check("a second start ends and brings up the first", first != null && second == null && SpinWait.SpinUntil(() => shown == 1, 3000), shown); }
        using (var third = Single.Take(lockDir, () => { })) Check("after it has closed the next one starts", third != null);
        Check("start at login goes through open, helpers survive", LoginItem.Plist("/Applications/Creaps Hub.app") is var pl && pl.Contains("<string>/usr/bin/open</string>") && pl.Contains("AbandonProcessGroup") && pl.Contains("/Applications/Creaps Hub.app"));

        // "Check for updates" always answers
        gh.ApiStatus = 500; m.CheckReleases(); m.CheckNow(); Pump(20, () => !m.Checking); Check("check: updates known from before are still named", m.HasUpdates && m.Notice == L.Get("updates.one") + ".", m.Notice); var fail = Model("None"); fail.RefreshInstalled(); fail.CheckNow(); Pump(20, () => !fail.Checking); Check("check: a failed check says so", fail.Notice == L.Get("check.unknown"), fail.Notice); gh.ApiStatus = 200;
        var fresh = Model("Two"); fresh.RefreshInstalled(); fresh.CheckReleases(); fresh.CheckNow(); Pump(20, () => !fresh.Checking); Check("check: asked while one is running, it still answers", fresh.Notice == L.Get("check.none"), fresh.Notice);

        // the Hub's own release
        const string H = "creaps-test/hub"; gh.Publish(H, "CreapsHub", "99.0.0", new byte[10]); Check("Hub update found", SelfUpdate.Check(H, out _) is { Version: "99.0.0" } hu && hu.Url.EndsWith(MacPackages.FileName("CreapsHub", "99.0.0")));
        gh.Publish(H, "CreapsHub", "99.0.0", null, mac: false); Check("Hub release for Windows only is not offered", SelfUpdate.Check(H, out _) == null); gh.Publish(H, "CreapsHub", HubInfo.Version, new byte[10]); Check("same Hub version is not offered", SelfUpdate.Check(H, out _) == null);

        Waiting(gh, Model, apps, Done);

        // remove
        string lib = Sys.Library; foreach (var id in new[] { "One", "Two" }) { foreach (var d in HubModel.DataFolders("Creaps." + id)) { Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "settings.json"), "{}"); } Directory.CreateDirectory(Path.Combine(lib, "LaunchAgents")); File.WriteAllText(Path.Combine(lib, "LaunchAgents", "Creaps." + id + ".plist"), "x"); }
        m.RefreshInstalled(); m.Uninstall(one); Check("remove asks first; data is kept unless chosen", m.Dialog?.Check != null && !m.Dialog.Checked && VersionAt(apps, "One") != null); m.Dialog = null;
        Start(); var ro = m.Remove(one, false); Pump(30, () => ro.IsCompleted);
        Check("removed: app in the Trash, settings kept, login item gone", VersionAt(apps, "One") == null && Directory.GetFileSystemEntries(Sys.TestTrash).Length == 1 && HubModel.DataFolders("Creaps.One").All(Directory.Exists) && !File.Exists(Path.Combine(lib, "LaunchAgents", "Creaps.One.plist")) && File.Exists(Path.Combine(lib, "LaunchAgents", "Creaps.Two.plist")) && !one.IsInstalled);
        var rm = m.Remove(two, true); Pump(30, () => rm.IsCompleted); Check("removed with its data, nothing else", VersionAt(apps, "Two") == null && !HubModel.DataFolders("Creaps.Two").Any(Directory.Exists) && HubModel.DataFolders("Creaps.One").All(Directory.Exists) && Directory.Exists(Path.Combine(lib, "Application Support", "Creaps")));

        // texts
        foreach (var kv in MacTexts.T) Check("text in two languages: " + kv.Key, kv.Value.Length == 2 && kv.Value.All(t => t.Length > 0) && Holes(kv.Value[0]) == Holes(kv.Value[1]));
    }

    /// <summary>What waits for an update: the number on the badges, when it is looked for, the Hub's own update, opened from an app.
    /// (Shared code: the same on Windows.) One 1.2.0 of 1.4.0 and Two 0.1.0 of 0.1.0 are installed.</summary>
    static void Waiting(FakeGitHub gh, Func<string[], HubModel> model, string apps, Func<HubModel, bool> done)
    {
        const string H = "creaps-test/hubself"; var now = DateTime.UtcNow;
        HubModel Fresh() { var x = model(new[] { "One", "Two" }); x.Catalog.HubRepo = H; x.RefreshInstalled(); return x; }
        void All(HubModel x) { x.CheckAll(); Check("  check finished", Pump(20, () => !x.Checking)); }
        gh.Publish(H, "CreapsHub", HubInfo.Version, new byte[10]);
        var m = Fresh(); int raised = 0; m.UpdatesChanged += () => raised++;
        Check("badge: nothing before the first check", m.UpdateCount == 0 && HubModel.BadgeNumber(0) == "" && m.UpdatesText == "");
        All(m);
        Check("badge: one app waits", m.UpdateCount == 1 && HubModel.BadgeNumber(1) == "1" && raised > 0 && m.UpdatesText == "1 update is ready" && m.PanelUpdateText == "1 update ready · Update", m.UpdatesText);
        Check("Hub: its version is always shown, and that it is the latest", m.HubChipText == "Hub " + HubInfo.Version && m.HubShowsTick && m.HubStatus == L.Get("hub.current") && m.HubDetail.StartsWith("Last checked") && m.HubCanCheck && !m.HubCanUpdate, m.HubStatus);
        gh.Publish(H, "CreapsHub", "99.0.0", new byte[10]); m.CheckNow(); Pump(20, () => !m.Checking);
        Check("badge: the Hub counts too, the answer says how many", m.UpdateCount == 2 && m.Notice == "2 updates are ready." && m.UpdateAllText == "Update all (2)", m.Notice);
        Check("Hub: update offered with its notes", m.HasHubUpdate && m.HubChipText == "Hub 99.0.0 is ready" && m.HubNotes.SequenceEqual(new[] { "First", "Second" }) && m.HubActionText == "Update" && m.HubUpdateCommand.CanExecute(null), m.HubStatus);
        L.Lang = "tr"; Check("Hub: notes in Turkish", m.HubNotes.SequenceEqual(new[] { "Birinci" }) && m.UpdatesText == "2 güncelleme hazır", m.UpdatesText); L.Lang = "en";
        gh.ApiStatus = 500; All(m); Check("a failed check forgets nothing", m.UpdateCount == 2 && m.HubStatus == "Hub 99.0.0 is ready.", m.HubStatus);
        gh.ApiStatus = 403; var limited = Fresh(); All(limited); Check("API limit: the Hub's update from the release page", limited.HasHubUpdate && limited.UpdateCount == 2, limited.HubStatus); gh.ApiStatus = 200;
        Check("badge: at most 9+", HubModel.BadgeNumber(9) == "9" && HubModel.BadgeNumber(10) == "9+");

        // looking again by itself, also in the tray
        All(m); now = DateTime.UtcNow; int asked = gh.Requests;
        m.LookAgain(now.AddMinutes(170)); Check("looks again: not before three hours", !m.Checking && gh.Requests == asked);
        m.LookAgain(now.AddMinutes(181)); Check("looks again: after three hours", m.Checking); Pump(20, () => !m.Checking);
        Check("looks again: one round is one question per app and one for the Hub", gh.Requests - asked == 3, gh.Requests - asked);
        MakeAside(apps, "One", "1.4.0", () => { m.LookAgain(DateTime.UtcNow); Check("badge: an app that updated itself no longer counts", m.UpdateCount == 1 && !m.Checking && m.PanelUpdateText == "Hub 99.0.0 is ready · Update", m.PanelUpdateText); }); m.RefreshInstalled();
        UpdateCheck.ApiBase = UpdateCheck.DownloadBase = "http://localhost:1"; var off = Fresh(); All(off); now = DateTime.UtcNow;
        Check("offline: the Hub says so", off.HubStatus == "Couldn't check: no internet connection." && !off.HubShowsTick && off.HubCanCheck, off.HubStatus);
        off.LookAgain(now.AddMinutes(8)); bool early = off.Checking; UpdateCheck.ApiBase = UpdateCheck.DownloadBase = gh.Base; off.LookAgain(now.AddMinutes(11)); bool soon = off.Checking; Pump(20, () => !off.Checking);
        Check("offline: tried again after ten minutes, then as usual", !early && soon && off.HasHubUpdate && off.NextCheck > DateTime.UtcNow.AddHours(2.9));

        // opened from an app
        AppItem page = null; bool news = false; m.OpenPageRequested += (a, n) => { page = a; news = n; };
        m.ShowTarget("Creaps.One"); Check("opened from an app: its update", page?.Name == "One" && news && !m.HubCardOpen); page = null;
        m.ShowTarget(Path.Combine(m.Apps[0].Installed.Dir, "One.app", "Contents", "MacOS", "One")); Check("  the same by the program that opened it", page?.Name == "One"); page = null;
        m.ShowTarget("Creaps.Two"); Check("opened from an app without an update: the Hub's own", page == null && m.HubCardOpen); m.HubCardOpen = false;
        m.ShowTarget("../../x"); m.ShowTarget(null); m.ShowTarget(""); m.ShowTarget("C:\\Windows\\explorer.exe"); Check("opened by anything else: just the Hub", page == null && !m.HubCardOpen);
        m.ShowTarget("hub"); Check("opened for the Hub itself", m.HubCardOpen); m.HubCardOpen = false;
        gh.Publish("creaps-test/two", "Two", "0.2.0", new byte[10]); typeof(HubModel).GetField("lastCheckAll", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(m, DateTime.UtcNow.AddMinutes(-5));
        m.ShowTarget("Creaps.Two"); bool waits = page == null && m.Checking && !m.HubCardOpen; Pump(20, () => !m.Checking); Check("the app knew first: looks, then shows it", waits && page?.Name == "Two" && !m.HubCardOpen, page?.Name);

        // the Hub's own update goes wrong (no Applications folder here): said calmly, nothing lost
        var run = typeof(HubModel).GetMethod("RunHubUpdate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); var found = SelfUpdate.Check(H, out _); bool closed = false;
        run.Invoke(m, new object[] { found, (Action)(() => closed = true) }); bool busy = m.HubUpdating && m.HubCardOpen && m.HubStatus.StartsWith("Downloading Hub 99.0.0"); m.Install(new[] { m.Apps[0] }); bool refused = !m.IsBusy; Pump(20, () => !m.HubUpdating);
        Check("Hub update: shown while it runs, no app is installed meanwhile", busy && refused);
        Check("Hub update failed: said calmly, offered again, still counted", !closed && m.HubFailed && m.HubStatus == L.Get("err.hub") && m.HubDetail.StartsWith("Nothing changed") && m.HubActionText == "Try again" && m.UpdateCount == 3, m.HubStatus);
        All(m); Check("  the next check clears it", !m.HubFailed && m.HubActionText == "Update");

        // everything at once: the apps first, the Hub last
        m.Dialog = null; m.HubCardOpen = false; MacInstaller.FailAt = "swap"; m.UpdateAllCommand.Execute(null); done(m); Pump(0.5); MacInstaller.FailAt = null;
        Check("update all: an app failed: the Hub stays open so it can be read", m.Dialog == null && !m.HubUpdating && m.Apps.Any(a => a.StatusIsError));
        gh.Publish("creaps-test/one", "One", "1.2.0", new byte[10]); gh.Publish("creaps-test/two", "Two", "0.1.0", new byte[10]); foreach (var a in m.Apps) { a.Message = null; a.MessageIsError = false; } All(m);
        m.UpdateAllCommand.Execute(null); Pump(5, () => m.Dialog != null); Check("update all: then the Hub's own update", m.UpdateCount == 1 && m.Dialog != null, m.Dialog?.Title); m.Dialog = null;
        gh.Publish(H, "CreapsHub", HubInfo.Version, new byte[10]); All(m); Check("badge: gone when nothing waits", m.UpdateCount == 0 && m.UpdatesText == "" && m.HubShowsTick);
    }

    /// <summary>Another version of an installed app, for a moment.</summary>
    static void MakeAside(string apps, string name, string version, Action a)
    {
        string app = Path.Combine(apps, name + ".app"), aside = Path.Combine(apps, "..", "aside-" + name); Directory.Move(app, aside);
        try { MakeApp(apps, name, "Creaps." + name, version); a(); } finally { Directory.Delete(app, true); Directory.Move(aside, app); }
    }

    /// <summary>A real Hub in ~/Applications finds the next version on a fake GitHub, downloads it, quits, is replaced and opened again.</summary>
    static void SelfUpdateLive(string box, string testApp, string nextApp)
    {
        if (!Mac || Environment.GetEnvironmentVariable("CI") != "true") { Check("only on a build machine: it uses ~/Applications", false); return; }
        Directory.CreateDirectory(box); string place = Path.Combine(Sys.Home, "Applications"), bundle = Path.Combine(place, "Creaps Hub.app"), data = Path.Combine(box, "data"), log = Path.Combine(data, "hub.log"), log2 = Path.Combine(Sys.Home, "Library", "Application Support", "Creaps", "Hub", "hub.log");
        if (Directory.Exists(bundle)) { Check("no Hub installed yet", false, bundle); return; }
        string Hub(string from, string version, string to)
        {
            var app = Path.Combine(to, "Creaps Hub.app"); var bin = Path.Combine(app, "Contents", "MacOS"); Directory.CreateDirectory(bin);
            foreach (var f in Directory.GetFiles(from)) if (Path.GetExtension(f) is "" or ".dylib") File.Copy(f, Path.Combine(bin, Path.GetFileName(f)));
            File.WriteAllText(Path.Combine(app, "Contents", "Info.plist"), Plist("Creaps.Hub", version, "CreapsHub")); foreach (var f in Directory.GetFiles(bin, "*.dylib")) Sign(f); Sign(app); return app;
        }
        using var gh = new FakeGitHub(); gh.Publish("onuravci-github/CreapsInstaller", "CreapsHub", "99.0.0", Zip(Hub(nextApp, "99.0.0", Path.Combine(box, "next")))); Hub(testApp, HubInfo.Version, place);
        string Read(string f) { try { using var s = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); return s.ReadToEnd(); } catch { return ""; } }
        bool Until(Func<bool> f, int s) => SpinWait.SpinUntil(() => { Thread.Sleep(100); return f(); }, s * 1000);
        Check("the old Hub opens", Sys.Open(bundle, new[] { "--data=" + data, "--api=" + gh.Base, "--test-hub-update" }) && Until(() => Restart.Snapshot(bundle) is { Count: 1 }, 30)); int old = Restart.Snapshot(bundle) is { Count: > 0 } l ? l[0].Pid : 0; var sw = Stopwatch.StartNew();
        Check("downloaded and checked", Until(() => Read(log).Contains("99.0.0 ready, closing to swap"), 60), sw.ElapsedMilliseconds + " ms");
        Check("the old Hub quit, the new one is in its place", Until(() => VersionAt(place, "Creaps Hub") == "99.0.0", 40), VersionAt(place, "Creaps Hub"));
        bool New() => Restart.Snapshot(bundle) is { Count: 1 } r && r[0].Pid != old && Read(log2).Contains("start: Creaps Hub 99.0.0");
        if (!Until(New, 12))
        {
            Console.WriteLine("NOTE  macOS asks before the new Hub's first opening (no Apple certificate), as the Hub says beforehand; allowed here by hand. Meanwhile:");
            foreach (var line in Sys.Tool("/bin/ps", 5000, "-axo", "pid=,ppid=,stat=,etime=,command=").output.Split('\n').Where(x => x.Contains("Creaps Hub.app") || x.Contains("creaps-hub-update") || x.Contains("/usr/bin/open") || x.Contains("System Settings"))) Console.WriteLine("  ps  " + (line.Length > 220 ? line[..220] : line).Replace('\n', ' '));
            Console.WriteLine("  hidden folder: " + string.Join(", ", Directory.GetDirectories(place, ".creaps-hub-*").SelectMany(d => Directory.GetFileSystemEntries(d)).Select(Path.GetFileName))); Sys.Tool("/usr/sbin/screencapture", 20_000, "-x", Path.Combine(box, "asks.png"));
            // the one macOS holds back is ended, then opened as after the user's permission
            foreach (var h in Restart.Snapshot(bundle) ?? new()) try { using var hp = Process.GetProcessById(h.Pid); hp.Kill(); hp.WaitForExit(5000); } catch (Exception e) { Console.WriteLine("  " + e.Message); }
            Sys.Tool("/usr/bin/xattr", 20_000, "-dr", "com.apple.quarantine", bundle); Thread.Sleep(1000); Sys.Open(bundle, new[] { "--updated" });
        }
        Check("the new Hub runs, only one", Until(New, 30), Restart.Snapshot(bundle)?.Count);
        Check("nothing hidden is left beside it", Until(() => Directory.GetDirectories(place, ".creaps-hub-*").Length == 0, 15)); Sys.Tool("/usr/sbin/screencapture", 20_000, "-x", Path.Combine(box, "after.png"));
        foreach (var f in new[] { log, log2 }) foreach (var line in Read(f).Split('\n').Where(x => x.Contains("hub:") || x.Contains("start:") || x.Contains("test:") || x.Contains("error"))) Console.WriteLine("  log  " + line.Trim());
        Restart.Close(bundle);
    }

    /// <summary>Apple Silicon and Intel: the right package by itself, the wrong one never.</summary>
    static void Kinds(string box, FakeGitHub gh, Action<HubModel> refresh, Func<HubModel, bool> done, Func<string[], HubModel> model)
    {
        string apps = Sys.AppFolders[0], was = MacPackages.Arch;
        // programs that begin like real ones (they can't be signed, so the signature isn't looked at here)
        byte[] Program(string kind) { var b = new byte[64]; new byte[] { 0xCF, 0xFA, 0xED, 0xFE, kind == "arm64" ? (byte)0x0C : (byte)0x07, 0, 0, 1 }.CopyTo(b, 0); return b; }
        byte[] Both() { var b = new byte[64]; new byte[] { 0xCA, 0xFE, 0xBA, 0xBE, 0, 0, 0, 2, 1, 0, 0, 7 }.CopyTo(b, 0); new byte[] { 1, 0, 0, 0x0C }.CopyTo(b, 28); return b; }
        Sys.SkipSignature = true;
        byte[] Pack(string version, byte[] program) => Package(box, "Chip", "Creaps.Chip", version, a => File.WriteAllBytes(Path.Combine(a, "Contents", "MacOS", "Chip"), program));
        void Publish(string version, params (string kind, byte[] program)[] packs)
        {
            const string repo = "creaps-test/chip"; string d = "/" + repo + "/releases/download/v" + version + "/"; var assets = new List<string>(); gh.Tags[repo] = "v" + version;
            foreach (var (kind, program) in packs) { MacPackages.Arch = kind; var zip = Pack(version, program); var f = MacPackages.FileName("Chip", version); gh.Files[d + f] = zip; gh.Files[d + f + ".sha256"] = Encoding.ASCII.GetBytes(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(zip)) + "  " + f); assets.Add(FakeGitHub.Asset(repo, version, f, zip.Length)); assets.Add(FakeGitHub.Asset(repo, version, f + ".sha256", 90)); }
            gh.Releases[repo] = FakeGitHub.Json(version, string.Join(",", assets));
        }
        string Kind() => string.Join("+", AppBundle.Read(Path.Combine(apps, "Chip.app"))?.Machines() ?? new[] { "?" });
        void Install(HubModel m) { m.Action(m.Apps[0]); done(m); }
        try
        {
            Publish("1.0.0", ("arm64", Program("arm64")), ("x64", Program("x64")));
            foreach (var kind in new[] { "x64", "arm64" })
            {
                MacPackages.Arch = kind; if (Directory.Exists(Path.Combine(apps, "Chip.app"))) Directory.Delete(Path.Combine(apps, "Chip.app"), true);
                var m0 = model(new[] { "Chip" }); refresh(m0); Install(m0); Check("kind: " + kind + " Mac gets the " + kind + " package", Kind() == kind && m0.Apps[0].IsInstalled, m0.Apps[0].StatusText + " " + Kind());
            }
            // an Intel copy on Apple Silicon
            Directory.Delete(Path.Combine(apps, "Chip.app"), true); MacPackages.Arch = "x64"; var old = model(new[] { "Chip" }); refresh(old); Install(old); bool intel = Kind() == "x64";
            Publish("1.1.0", ("arm64", Program("arm64")), ("x64", Program("x64"))); MacPackages.Arch = "arm64"; var m = model(new[] { "Chip" }); var chip = m.Apps[0]; refresh(m); bool offered = chip.HasUpdate; Install(m);
            Check("kind: the Intel version on Apple Silicon becomes arm64 at its next update", intel && offered && Kind() == "arm64" && chip.Installed.Version == "1.1.0", chip.StatusText);
            // only the wrong kind
            Publish("1.2.0", ("x64", Program("x64"))); MacPackages.Arch = "arm64"; refresh(m); Check("kind: new version only for Intel: said so, not offered", !chip.HasUpdate && chip.StatusText == "Installed · 1.1.0. 1.2.0 is only for Intel Macs." && chip.ActionText == "Open", chip.StatusText);
            Directory.Delete(Path.Combine(apps, "Chip.app"), true); refresh(m); Check("kind: only for Intel, not installed: said so, no button", chip.StatusText == L.Get("only.intel") && !chip.CanAct && !m.CanInstallAll, chip.StatusText);
            gh.ApiStatus = 403; refresh(m); Check("kind: the same through the release page (API limit)", chip.StatusText == L.Get("only.intel") && !chip.CanAct, chip.StatusText); gh.ApiStatus = 200;
            Publish("1.2.1", ("arm64", Program("arm64"))); MacPackages.Arch = "x64"; refresh(m); Check("kind: only for Apple Silicon on an Intel Mac", chip.StatusText == L.Get("only.silicon") && !chip.CanAct, chip.StatusText);
            // the file says one thing, the program inside another
            Publish("1.3.0", ("arm64", Program("x64"))); MacPackages.Arch = "arm64"; refresh(m); Install(m); Check("kind: a package with the wrong program inside is refused", chip.StatusText == L.Get("err.package") && !chip.IsInstalled, chip.StatusText);
            Publish("1.4.0", ("arm64", Both())); MacPackages.Arch = "arm64"; refresh(m); Install(m); Check("kind: a program for both is fine", Kind() == "x64+arm64" && chip.Installed?.Version == "1.4.0", chip.StatusText);
            // the Hub itself
            Publish("1.5.0"); const string H = "creaps-test/hubkind"; string An(string k) => FakeGitHub.Asset(H, "99.0.0", "CreapsHub-99.0.0-Mac-" + k + ".zip", 5) + "," + FakeGitHub.Asset(H, "99.0.0", "CreapsHub-99.0.0-Mac-" + k + ".zip.sha256", 5);
            gh.Releases[H] = FakeGitHub.Json("99.0.0", An("x64") + "," + An("arm64"));
            foreach (var k in new[] { "arm64", "x64" }) { MacPackages.Arch = k; Check("kind: the Hub's own update on " + k, SelfUpdate.Check(H, out _)?.Url.EndsWith("-Mac-" + k + ".zip") == true); }
            gh.Releases[H] = FakeGitHub.Json("99.0.0", An("x64")); MacPackages.Arch = "arm64"; Check("kind: Hub release only for Intel is not taken", SelfUpdate.Check(H, out _) == null);
        }
        finally { MacPackages.Arch = was; Sys.SkipSignature = false; if (Directory.Exists(Path.Combine(apps, "Chip.app"))) Directory.Delete(Path.Combine(apps, "Chip.app"), true); }
    }

    static string Holes(string s) => string.Concat(System.Text.RegularExpressions.Regex.Matches(s, @"\{\d\}").Select(x => x.Value).Order());
    static byte[] Noise(int n) { var b = new byte[n]; new Random(5).NextBytes(b); return b; }
    /// <summary>How long Restart.Close waits (tests don't want 20 seconds).</summary>
    public static int closeSeconds = 20;

    /// <summary>The script that swaps the Hub itself, with a stand-in for "open".</summary>
    static void UpdateScript(string box)
    {
        var sh = Mac ? "/bin/sh" : Environment.GetEnvironmentVariable("CREAPS_SH");
        foreach (var breaks in new[] { false, true })
        {
            var d = Path.Combine(box, "Hub test " + breaks); var app = MakeApp(d, "Creaps Hub", "Creaps.Hub", "1.0"); var st = Path.Combine(d, ".creaps-hub-x"); Directory.CreateDirectory(Path.Combine(st, "old")); Directory.CreateDirectory(Path.Combine(st, "new"));
            if (!breaks) MakeApp(Path.Combine(st, "new"), "Creaps Hub", "Creaps.Hub", "2.0");
            var log = Path.Combine(d, "log.txt");
            var psi = new ProcessStartInfo(sh) { UseShellExecute = false, RedirectStandardError = true };
            foreach (var a in new[] { "-c", "open() { echo \"$*\" >> \"" + log.Replace('\\', '/') + "\"; }\n" + SelfUpdate.Script.Replace("\r", ""), "x", "999999", app.Replace('\\', '/'), st.Replace('\\', '/'), breaks ? "0" : "1" }) psi.ArgumentList.Add(a);
            // the first time there really is a Hub to wait for
            using var hub = breaks ? null : Process.Start(new ProcessStartInfo(sh) { UseShellExecute = false, ArgumentList = { "-c", "echo $$ > \"" + d.Replace('\\', '/') + "/pid\"; sleep 2" } }); var sw = Stopwatch.StartNew();
            if (hub != null) { SpinWait.SpinUntil(() => File.Exists(Path.Combine(d, "pid")) && new FileInfo(Path.Combine(d, "pid")).Length > 1, 5000); psi.ArgumentList[3] = File.ReadAllText(Path.Combine(d, "pid")).Trim(); }
            using var p = Process.Start(psi); p.WaitForExit(60000); if (hub != null) Check("Hub update script: waits until the old Hub has ended", hub.HasExited || hub.WaitForExit(300), sw.ElapsedMilliseconds + " ms"); var said = File.Exists(log) ? File.ReadAllText(log) : "";
            if (!breaks) Check("Hub update script: swapped, opened, settings page shown", VersionAt(d, "Creaps Hub") == "2.0" && !Directory.Exists(st) && said.Contains("--updated") && said.Contains("Security"), said.Trim());
            else Check("Hub update script: new one missing, the old one comes back", VersionAt(d, "Creaps Hub") == "1.0" && said.Contains("--update-failed"), said.Trim());
        }
    }

    // ---------- on a real Mac ----------

    /// <summary>The Hub closes apps from a worker while its main thread runs the system's loop; AppKit relies on that loop.</summary>
    static void LiveWithLoop(string box, string testApp)
    {
        if (!Mac) { Check("needs a Mac", false); return; }
        if (testApp == null || !File.Exists(Path.Combine(testApp, "CreapsHub"))) { Check("--testapp: a published test build", false, testApp); return; }
        Native.LoadAppKit(); Native.Send(Native.objc_getClass("NSApplication"), Native.Sel("sharedApplication"));
        var t = Task.Run(() => Live(box, Path.GetFullPath(testApp)));
        while (!t.IsCompleted) { Native.RunLoop(0.05); Thread.Sleep(5); }
        foreach (var l in File.ReadLines(Path.Combine(Paths.Root, "hub.log")).Where(l => l.Contains("] close:"))) Console.WriteLine("  log  " + l);
        t.GetAwaiter().GetResult();
    }

    static void Live(string box, string testApp)
    {
        Sandbox(box); Sys.TestNeedsApproval = null; Sys.TestTrash = null; Sys.TestOpen = null; string apps = Sys.AppFolders[0];
        Console.WriteLine(Environment.OSVersion + " " + MacPackages.Arch + ", " + Sys.Tool("/usr/sbin/spctl", 10_000, "--status").output.Trim());
        // the Hub's own test build under another name: an app made, packed and signed like every Creaps app
        string Quitter(string version)
        {
            var app = Path.Combine(box, "make", version, "Quitter.app"); var bin = Path.Combine(app, "Contents", "MacOS"); Directory.CreateDirectory(bin);
            foreach (var f in Directory.GetFiles(testApp)) if (Path.GetExtension(f) is "" or ".dylib") File.Copy(f, Path.Combine(bin, Path.GetFileName(f)));
            File.WriteAllText(Path.Combine(app, "Contents", "Info.plist"), Plist("Creaps.Quitter", version, "CreapsHub"));
            foreach (var f in Directory.GetFiles(bin, "*.dylib")) Sign(f);
            Sign(app); return app;
        }
        MacInstaller.Staged Stage(string v, string dir) { var z = Path.Combine(box, "dl" + v, "p.zip"); Directory.CreateDirectory(Path.GetDirectoryName(z)); File.WriteAllBytes(z, Zip(Quitter(v))); return MacInstaller.Stage(z, "Creaps.Quitter", "Quitter", v, dir); }
        var bundle = Path.Combine(apps, "Quitter.app"); var data = Path.Combine(box, "data");
        // opened without the mark, as after the user's permission
        List<Restart.Running> Start(params string[] more)
        {
            Sys.Tool("/usr/bin/xattr", 10_000, "-dr", "com.apple.quarantine", bundle);
            Check("opens " + string.Join(" ", more), Sys.Open(bundle, new[] { "--minimized", "--data=" + data }.Concat(more).ToArray()));
            List<Restart.Running> l = null; SpinWait.SpinUntil(() => { Thread.Sleep(50); return (l = Restart.Snapshot(bundle)) is { Count: > 0 }; }, 30_000);
            return l ?? new();
        }
        bool Launched(int pid) => SpinWait.SpinUntil(() => { Thread.Sleep(100); return Native.FinishedLaunching(pid); }, 30_000);

        MacInstaller.Swap(Stage("1.0", null), "Creaps.Quitter"); var mark = Native.GetQuarantine(bundle);
        Check("installed app carries the downloaded mark", mark?.StartsWith("0181;") == true && Native.GetQuarantine(AppBundle.Read(bundle).ExecutablePath) != null, mark);
        Check("the mark doesn't break the signature", Sys.SignatureProblem(bundle) == null, Sys.SignatureProblem(bundle));
        var assess = Sys.Tool("/usr/sbin/spctl", 30_000, "--assess", "--type", "execute", "-v", bundle); Console.WriteLine("Gatekeeper says: " + assess.exit + " " + assess.output.Trim());
        if (Sys.Tool("/usr/sbin/spctl", 10_000, "--status").output.Contains("disabled")) Console.WriteLine("SKIP  Gatekeeper is off on this Mac: whether it asks before the first opening");
        else Check("macOS will ask before the first opening", Sys.NeedsApproval(bundle, wait: true));

        // an open app: asked, closes, is replaced
        var running = Start(); Check("found running, with its arguments", running.Count == 1 && running[0].Args.Contains("--minimized"), string.Join(" | ", running.Select(r => r.Exe + " " + r.Args)));
        Check("it has finished starting", running.Count == 1 && Launched(running[0].Pid));
        var next = Stage("2.0", apps); var sw = Stopwatch.StartNew(); bool closed = Restart.Close(bundle); Check("asked to quit, it closes", closed, sw.ElapsedMilliseconds + " ms");
        Check("it quit by itself, it wasn't ended", File.Exists(Path.Combine(data, "quit.txt")));
        if (closed) { MacInstaller.Swap(next, "Creaps.Quitter"); Check("replaced", VersionAt(apps, "Quitter") == "2.0" && Directory.GetDirectories(apps, ".*").Length == 0); }
        // asked in the very moment it starts
        File.Delete(Path.Combine(data, "quit.txt")); running = Start(); sw.Restart(); Check("asked while it is still starting, it closes too", running.Count == 1 && Restart.Close(bundle), sw.ElapsedMilliseconds + " ms"); Check("  by itself", File.Exists(Path.Combine(data, "quit.txt")));
        // an app that answers "not now" (unsaved work)
        running = Start("--asks"); int pid = running.Count == 1 ? running[0].Pid : 0; Check("  has finished starting", Launched(pid)); sw.Restart();
        Check("an app that doesn't want to quit is left alone", pid > 0 && !Restart.Close(bundle, 8) && Restart.Snapshot(bundle) is { Count: 1 } still && still[0].Pid == pid && File.Exists(Path.Combine(data, "asked.txt")), sw.ElapsedMilliseconds + " ms");
        try { using var p = Process.GetProcessById(pid); p.Kill(); p.WaitForExit(10_000); } catch (Exception e) { Console.WriteLine("  cleanup: " + e.Message); }   // the test's own app

        Check("moves to the Trash", Sys.Trash(bundle) is var why && why == null && !Directory.Exists(bundle), why);
        Check("processor", MacPackages.Arch == (Sys.Tool("/usr/sbin/sysctl", 5000, "-n", "hw.optional.arm64").output.Trim() == "1" ? "arm64" : "x64"), MacPackages.Arch);
        AppletNote(box);
    }

    /// <summary>Not a check: how an AppleScript applet (no Creaps app is one) answers the same request. It stayed open in the first run.</summary>
    static void AppletNote(string box)
    {
        try
        {
            var app = Path.Combine(box, "Applet.app"); Sys.Tool("/usr/bin/osacompile", 60_000, "-s", "-o", app, "-e", "on idle", "-e", "return 60", "-e", "end idle");
            Sys.Open(app); if (!SpinWait.SpinUntil(() => { Thread.Sleep(100); return Restart.Snapshot(app) is { Count: > 0 }; }, 15_000)) { Console.WriteLine("NOTE  the applet didn't start"); return; }
            int pid = Restart.Snapshot(app)[0].Pid; Thread.Sleep(3000);
            var answer = Native.AskToQuit(pid, true, out var state); bool gone = SpinWait.SpinUntil(() => { Thread.Sleep(100); return !Restart.IsRunning(app); }, 8000);
            Console.WriteLine("NOTE  AppleScript applet: " + answer + ", " + state + (gone ? ", closed" : ", still open; ps: " + Sys.Tool("/bin/ps", 5000, "-o", "pid=,stat=,wchan=,comm=", "-p", pid.ToString()).output.Trim()));
            if (!gone) { using var p = Process.GetProcessById(pid); p.Kill(); }
        }
        catch (Exception e) { Console.WriteLine("NOTE  applet: " + e.Message); }
    }

    /// <summary>Lets the running app's own loop go on for a while.</summary>
    static void Pump2(double seconds) { var f = new DispatcherFrame(); DispatcherTimer.RunOnce(() => f.Continue = false, TimeSpan.FromSeconds(seconds)); Dispatcher.UIThread.PushFrame(f); }

    static int PanelTest()
    {
        int code = 1; bool policyOk = false;
        var t = new Thread(() => { Thread.Sleep(90_000); Console.WriteLine("FAIL  timed out"); Environment.Exit(1); }) { IsBackground = true }; t.Start();
        AppBuilder.Configure<App>().UsePlatformDetect().WithHubFont().With(new MacOSPlatformOptions { ShowInDock = false }).AfterSetup(_ => DispatcherTimer.RunOnce(() =>
        {
            var policy = (long)Native.Send(Native.Send(Native.objc_getClass("NSApplication"), Native.Sel("sharedApplication")), Native.Sel("activationPolicy")); Console.WriteLine((policy == 1 ? "PASS" : "FAIL") + "  started in the menu bar only: no Dock icon  [" + policy + "]"); policyOk = policy == 1;
            HubModel.Current.TestHubState("ready"); HubModel.Current.HubCardOpen = false;
            // the window: are the system's buttons in line with the logo, and can the Hub's own buttons in the bar still be clicked?
            App.OpenHub(); DispatcherTimer.RunOnce(() =>
            {
                var w = (Application.Current.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime).Windows.OfType<MainWindow>().First(); var gear = w.FindControl<Button>("SettingsButton"); var g = gear.TranslatePoint(new Point(20, 18), w).Value;
                foreach (var when in new[] { "opened", "resized" })
                {
                    if (when == "resized") { w.Width = 1100; w.Height = 700; Pump2(1); g = gear.TranslatePoint(new Point(20, 18), w).Value; }
                    var (bx, by, hit) = Native.WindowButtonPlace(w.TryGetPlatformHandle().Handle, g.X, g.Y); bool fine = Math.Abs(by - 32) <= 2 && bx is > 15 and < 45, reach = hit.StartsWith("Avn"); if (!fine || !reach) policyOk = false;
                    Console.WriteLine((fine ? "PASS" : "FAIL") + $"  {when}: window buttons in line with the logo  [{bx:0},{by:0}]"); Console.WriteLine((reach ? "PASS" : "FAIL") + $"  {when}: the settings button can be reached  [{hit}]");
                    Sys.Tool("/usr/sbin/screencapture", 20_000, "-x", Path.Combine(Paths.Root, "window-" + when + ".png"));
                }
                // Avalonia's own menu items: found and named, the keys left to the menu
                var names = NativeMenu.GetMenu(Application.Current).Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).Select(i => i.Header).ToArray(); bool named = new[] { "services", "hide", "hideOthers", "showAll", "quit" }.All(k => names.Contains(L.Get("bar." + k))) && names.Length == 8 && NativeMenu.GetIsNativeMenuExported(w);
                if (!named) policyOk = false; Console.WriteLine((named ? "PASS" : "FAIL") + "  menu bar: every item has the Hub's text  [" + string.Join(" | ", names) + "]");
                bool dock = Native.DockBadgeNow() == "1"; if (!dock) policyOk = false; Console.WriteLine((dock ? "PASS" : "FAIL") + "  the Dock icon has the number  [" + Native.DockBadgeNow() + "]");
                // the Dock of the build machines shows no running apps until it is started again: a picture with the badge on the Hub's icon
                if (Environment.GetEnvironmentVariable("CI") == "true") { Sys.Tool("/usr/bin/killall", 5000, "Dock"); Pump2(6); Sys.Tool("/usr/sbin/screencapture", 20_000, "-x", Path.Combine(Paths.Root, "dock.png")); }
                w.ToMenuBar();
            }, TimeSpan.FromSeconds(3));
            DispatcherTimer.RunOnce(() => {
            HubModel.Current.TestHubState("ready"); HubModel.Current.HubCardOpen = false; StatusItem.Show(); Pump2(1.5); var (native, x, y) = StatusItem.TestClick();
            var (shown, bf, ib, through) = StatusItem.TestBadge(); bool inside2 = shown && through && bf.X >= 0 && bf.Y >= 0 && bf.X + bf.W <= ib.W + 0.5 && bf.Y + bf.H <= ib.H + 0.5; if (!inside2) policyOk = false;
            Console.WriteLine((inside2 ? "PASS" : "FAIL") + $"  the menu bar icon has the red number, clicks go through it  [badge {bf.X:0.#},{bf.Y:0.#} {bf.W:0.#}x{bf.H:0.#} in {ib.W:0.#}x{ib.H:0.#}, through {through}]");
            Console.WriteLine($"native={native} icon at {x:0},{y:0}");
            DispatcherTimer.RunOnce(() =>
            {
                var p = (Application.Current.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Windows.OfType<PanelWindow>().FirstOrDefault();
                bool good = native && p != null && Math.Abs(p.Position.Y - y) < 40 && y is > 10 and < 80; Console.WriteLine((good ? "PASS" : "FAIL") + "  the panel opens under the menu bar icon  [" + p?.Position + "]"); code = good && policyOk ? 0 : 1;
                Sys.Tool("/usr/sbin/screencapture", 20_000, "-x", Path.Combine(Paths.Root, "panel.png")); Environment.Exit(code);
            }, TimeSpan.FromSeconds(3));
            }, TimeSpan.FromSeconds(22));
        }, TimeSpan.FromSeconds(6))).StartWithClassicDesktopLifetime(new[] { "--minimized" });
        return code;
    }

    // ---------- pictures ----------

    /// <summary>The two pictures of the menu bar icon as StatusItem places them.</summary>
    static Control MenuBarPicture(int n, int k)
    {
        Avalonia.Media.Imaging.Bitmap B(byte[] png) => new(new MemoryStream(png)); double s = UpdateBadge.Badge;
        var p = new Canvas { Width = UpdateBadge.Width * k, Height = (UpdateBadge.Height + 2) * k };
        var f = new Image { Source = B(UpdateBadge.Flame()), Width = UpdateBadge.Width * k, Height = UpdateBadge.Height * k, OpacityMask = null }; var b = new Image { Source = B(UpdateBadge.Number(n)), Width = s * k, Height = s * k };
        var grey = new Border { Width = f.Width, Height = f.Height, Background = Avalonia.Media.Brushes.Gray, OpacityMask = new Avalonia.Media.ImageBrush(B(UpdateBadge.Flame())) }; Canvas.SetTop(grey, k); p.Children.Add(grey);
        Canvas.SetLeft(b, (UpdateBadge.Width - s) * k); p.Children.Add(b); return p;
    }

    static void Shots(string dir)
    {
        Directory.CreateDirectory(dir); var box = Path.Combine(Paths.Root, "sandbox"); Sandbox(box); string apps = Sys.AppFolders[0];
        Headless(); var cat = Catalog.Load(); var m = new HubModel(cat);
        AppItem App_(string n) => m.Apps.First(a => a.Name == n);
        ReleaseInfo Rel(string v, double mb) => new() { Version = v, Size = (long)(mb * 1048576), SetupUrl = "x", ShaUrl = "x", SetupName = "x", NotesEn = "- A quieter start: the app opens faster.\n- Drag several files at once.\n- Fixed: the window remembers its size.", NotesTr = "- Daha hızlı açılış.\n- Birden çok dosyayı aynı anda sürükle.\n- Düzeltildi: pencere boyutunu hatırlıyor." };
        foreach (var (n, v, mb) in new[] { ("Painter", "0.0.5", 71.0), ("Cutline", "0.0.4", 118), ("Capture", "0.0.7", 96), ("Alchemy", "0.0.6", 104), ("Scrapbook", "0.0.7", 48), ("Tidy", "0.0.11", 41) }) { App_(n).CheckResult = Releases.Result.Ok; App_(n).Release = Rel(v, mb); }
        App_("Bridge").CheckResult = Releases.Result.NotFound; App_("Bridge").Release = null;
        Releases.OtherMac[App_("Toolbelt").C.Repo] = "0.0.6"; App_("Toolbelt").CheckResult = Releases.Result.OtherMac; App_("Toolbelt").Release = null; MacPackages.Arch = "arm64";
        foreach (var (n, v) in new[] { ("Tidy", "0.0.11"), ("Painter", "0.0.4"), ("Scrapbook", "0.0.7") }) MakeApp(apps, n, "Creaps." + n, v);
        Sys.TestNeedsApproval = b => b.Contains("Scrapbook"); m.RefreshInstalled();
        var w = new MainWindow(m); w.Show();
        void Shot(string name, Window of = null)
        {
            Pump(0.5); using var b = (of ?? w).CaptureRenderedFrame(); Check("picture " + name, b != null && b.PixelSize.Width > 100);
#pragma warning disable CS0618
            b?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
        }
        Button Find(Func<Button, bool> f) => w.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && f(b));
        void Click(Control c) { var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), w).Value; w.MouseMove(p); w.MouseDown(p, MouseButton.Left); w.MouseUp(p, MouseButton.Left); Pump(0.4); }
        void Esc() { w.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null); Pump(0.4); }

        foreach (var (size, weight) in new[] { (11.5, Avalonia.Media.FontWeight.Normal), (13, Avalonia.Media.FontWeight.SemiBold), (14, Avalonia.Media.FontWeight.SemiBold), (26, Avalonia.Media.FontWeight.SemiBold), (30, Avalonia.Media.FontWeight.Bold) })
        {
            // the highest coloured row of a text, as the window draws it
            int Top(string s)
            {
                var box2 = new Border { Background = Avalonia.Media.Brushes.Black, Padding = new Thickness(0, 20), Child = new TextBlock { Text = s, FontSize = size, FontWeight = weight, Foreground = Avalonia.Media.Brushes.White } };
                var tw = new Window { Width = 200, Height = 120, Content = box2, Background = Avalonia.Media.Brushes.Black }; tw.Show(); Pump(0.1);
                using var f = tw.CaptureRenderedFrame(); int wpx = f.PixelSize.Width, hpx = f.PixelSize.Height; var px = new byte[wpx * hpx * 4];
                unsafe { fixed (byte* p = px) f.CopyPixels(new PixelRect(0, 0, wpx, hpx), (IntPtr)p, px.Length, wpx * 4); }
                tw.Close(); for (int i = 0; i < px.Length; i += 4) if (px[i] > 70) return i / 4 / wpx; return -1;
            }
            int o = Top("O"), dots = Top("Ö"), i1 = Top("I"), i2 = Top("İ");
            Check($"dots of Ö and İ are whole at {size}", o - dots >= size * 0.12 && i1 - i2 >= size * 0.12, $"{o - dots}, {i1 - i2} rows above the letter");
        }
        Check("the interface font is Inter", Avalonia.Media.FontManager.Current.TryGetGlyphTypeface(new Avalonia.Media.Typeface(w.FontFamily, weight: Avalonia.Media.FontWeight.SemiBold), out var face) && face.FamilyName.StartsWith("Inter") && face.Weight == Avalonia.Media.FontWeight.SemiBold, face?.FamilyName + " " + face?.Weight);
        void Whole(string when) { var cut = w.Hub.Cards.GetVisualDescendants().OfType<TextBlock>().Where(t => m.Apps.Any(x => x.Description == t.Text) && t.TextLayout.TextLines.Any(l => l.HasCollapsed)).Select(t => t.Text).ToList(); Check("no description is cut off: " + when, cut.Count == 0, string.Join(" | ", cut)); }
        Shot("01-home"); Whole("first size");
        w.MouseMove(w.Hub.Cards.CardOf(App_("Cutline")).TranslatePoint(new Point(60, 60), w).Value); Shot("02-home-hover"); w.MouseMove(new Point(700, 90));
        App_("Cutline").Phase = Phase.Downloading; App_("Cutline").Progress = 0.38; App_("Painter").Phase = Phase.Installing; App_("Painter").Progress = 0.8; App_("Capture").Phase = Phase.Queued; App_("Alchemy").MessageIsError = true; App_("Alchemy").Message = L.Get("err.package");
        m.RaiseCounts(); Shot("03-installing"); foreach (var a in m.Apps) { a.Phase = Phase.None; a.Progress = 0; a.Message = null; a.MessageIsError = false; } m.RaiseCounts();
        Click(w.Hub.Cards.CardOf(App_("Tidy"))); Check("a click on a card opens its page", w.Hub.PageOpen && m.Selected == App_("Tidy")); Pump(12, () => m.Selected.Screens.All(s => s.Thumb != null || s.Failed)); Shot("04-page");
        Click(Find(b => b.Name == "TabNews")); Shot("05-whats-new"); Check("tabs work", m.WhatsNewTab); Click(Find(b => b.Name == "TabFeatures"));
        var strip = w.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("thumb") && b.IsEffectivelyVisible).ToList(); Click(strip[0]); Check("a click on a picture shows it large", m.LightboxOpen); Pump(8, () => m.LightboxItem?.Full != null); Shot("06-lightbox");
        w.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null); Pump(0.2); Check("arrow key: next picture", m.Lightbox == 1); Esc(); Check("Esc closes the picture, not the page", !m.LightboxOpen && w.Hub.PageOpen);
        void Beside() { var at = new Point(500, 84); w.MouseDown(at, MouseButton.Left); w.MouseUp(at, MouseButton.Left); Pump(0.2); }
        m.Lightbox = 0; Pump(0.2); Beside(); Check("a click beside the picture closes it, not the page", !m.LightboxOpen && w.Hub.PageOpen);
        Click(Find(b => b.Classes.Contains("more") && b.Classes.Contains("big"))); Shot("07-page-menu"); Esc(); Check("Esc closes the menu", !w.Overlay.IsOpen && w.Hub.PageOpen);
        App_("Tidy").Phase = Phase.Downloading; App_("Tidy").Progress = 0.5; Shot("08-page-installing"); App_("Tidy").Phase = Phase.None; App_("Tidy").Progress = 0; Esc(); Check("Esc: back to the cards", !w.Hub.PageOpen);
        // the keys of a Mac (Ctrl stands for the command key in the preview)
        var cmd = Mac ? RawInputModifiers.Meta : RawInputModifiers.Control; void Press(Key k, PhysicalKey ph, RawInputModifiers mod = RawInputModifiers.None) { w.KeyPress(k, mod, ph, null); Pump(0.4); }
        foreach (var (k, ph) in new[] { (Key.Left, PhysicalKey.ArrowLeft), (Key.OemOpenBrackets, PhysicalKey.BracketLeft) }) { w.Hub.Open(App_("Tidy"), false); Press(k, ph, cmd); Check("command + " + k + ": back to the cards", !w.Hub.PageOpen); }
        int said = 0; var question = new HubDialog { Title = "Test", Text = "Test" }; question.Buttons.Add(("No", "", () => { said = 1; return true; })); question.Buttons.Add(("Yes", "primary", () => { said = 2; return true; }));
        m.Dialog = question; Pump(0.2); Press(Key.Tab, PhysicalKey.Tab); Find(b => b.Content as string == "No").Focus(NavigationMethod.Tab); Shot("08b-focus-ring"); Press(Key.Enter, PhysicalKey.Enter); Check("Return presses the main button, whatever has the keyboard", said == 2 && m.Dialog == null, said);
        // the menus at the top of the screen, with the items Avalonia adds on a Mac with a screen (--paneltest checks the real ones)
        var bar = NativeMenu.GetMenu(Application.Current); if (!bar.Items.OfType<NativeMenuItem>().Any(i => i.Header == "Services")) foreach (var h in new[] { "Services", "Hide Creaps Hub", "Hide Others", "Show All", "Quit" }) bar.Add(new NativeMenuItem(h));
        var windowMenus = NativeMenu.GetMenu(w); string Names() => string.Join(" | ", bar.Items.Concat(windowMenus.Items).Concat(windowMenus.Items.OfType<NativeMenuItem>().SelectMany(i => i.Menu.Items)).OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).Select(i => i.Header));
        var lang = L.Lang; foreach (var l in new[] { "en", "tr", lang }) { L.Set(l); ((App)Application.Current).NameMenu(); Check("menus are all in one language: " + l, Names() == string.Join(" | ", new[] { "about", "settings", "check", "services", "hide", "hideOthers", "showAll", "quit", "file", "window", "close", "minimize", "zoom" }.Select(k => L.Get("bar." + k))), Names()); }
        w.Hub.Open(App_("Bridge"), false); Shot("09-page-not-on-mac"); Check("not on Mac: no action buttons on the page", !w.Hub.Page.GetVisualDescendants().OfType<Button>().Any(b => b.Classes.Contains("big") && b.IsEffectivelyVisible)); w.Hub.Back(false); Pump(0.2);
        Click(Find(b => b.Classes.Contains("more") && b.DataContext == App_("Scrapbook"))); Shot("10-card-menu"); Esc();
        w.ShowSettings(); Shot("11-settings"); Esc();
        m.Open(App_("Scrapbook")); Shot("12-allow"); Check("Esc closes the dialog", m.Dialog != null); Esc(); Check("closed", m.Dialog == null);
        m.Uninstall(App_("Tidy")); Shot("13-remove");
        var inside = new List<bool>(); for (int i = 0; i < 6; i++) { w.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null); Pump(0.05); inside.Add(w.FocusManager.GetFocusedElement() is Visual fv && fv.GetVisualAncestors().Contains(w.Overlay)); }
        Check("Tab stays inside the question", inside.All(x => x), string.Join(",", inside)); Esc();
        m.Uninstall(App_("Tidy")); Pump(0.3); Press(Key.Enter, PhysicalKey.Enter); Check("Return never removes an app or changes the choice", m.Dialog is { Checked: false } && App_("Tidy").Installed != null && App_("Tidy").Phase == Phase.None); Esc();
        w.ShowSettings(); Pump(0.2); Click(Find(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == L.Get("settings.why")))); Shot("14-why"); Esc();
        m.ShowNotInApplications(); Shot("15-place"); Esc();
        m.GetType().GetMethod("ShowAppManagement", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(m, new object[] { App_("Painter") }); Shot("16-app-management"); Esc();
        m.ShowUpdateFailed(); Shot("16b-hub-failed"); Esc(); HubSettings.Current.Allowed.Add("Creaps.Scrapbook 0.0.6"); m.Open(App_("Scrapbook")); Shot("16c-allow-again"); Esc(); HubSettings.Current.Allowed.Clear();
        m.ShowNotice(L.F("remove.done", "Tidy")); Shot("17-notice"); m.Notice = null;
        var panel = new PanelWindow(m); panel.Show(); Shot("18-panel", panel); panel.Close();
        foreach (var n in new[] { "Tidy", "Painter", "Scrapbook" }) Directory.Delete(Path.Combine(apps, n + ".app"), true); m.RefreshInstalled(); panel = new PanelWindow(m); panel.Show(); Shot("19-panel-empty", panel); panel.Close();
        w.Width = 900; w.Height = 600; Pump(0.5); Shot("20-small"); Whole("small window"); w.Hub.Open(App_("Painter"), false); Shot("21-small-page"); w.Hub.Back(false);
        var before = L.Lang; Click(Find(b => b.Command == m.LangCommand)); Check("language button changes the screen", L.Lang != before && w.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && t.Text == (before == "tr" ? "Apps" : "Uygulamalar"))); Shot("22-other-language"); L.Set(before);

        // updates: none, one, several; the Hub's own card in every state; the panel; the menu bar's badge
        w.Width = 1280; w.Height = 800; foreach (var (n, v) in new[] { ("Tidy", "0.0.11"), ("Painter", "0.0.5"), ("Scrapbook", "0.0.7"), ("Capture", "0.0.7") }) MakeApp(apps, n, "Creaps." + n, v); Sys.TestNeedsApproval = _ => false;
        void Put(string n, string v) { Directory.Delete(Path.Combine(apps, n + ".app"), true); MakeApp(apps, n, "Creaps." + n, v); m.RefreshInstalled(); }
        void Panel(string name) { var p2 = new PanelWindow(m); p2.Show(); Shot(name, p2); p2.Close(); }
        Button Named(string n) => w.FindControl<Button>(n);
        m.RefreshInstalled(); m.TestHubState("current"); m.HubCardOpen = false; Shot("30-none"); Check("no update: the Hub's version is shown all the same", m.UpdateCount == 0 && Named("HubChip").IsEffectivelyVisible && !Named("HubChipReady").IsEffectivelyVisible); Panel("31-none-panel");
        Click(Named("HubChip")); Shot("32-hub-current"); Check("a click on it opens the Hub's card", m.HubCardOpen && Named("HubCheck").IsEffectivelyVisible); Esc(); Check("Esc closes it", !m.HubCardOpen);
        Put("Tidy", "0.0.10"); Shot("33-one"); Check("one update", m.UpdateCount == 1); Panel("34-one-panel");
        Put("Painter", "0.0.4"); Put("Capture", "0.0.6"); m.TestHubState("ready"); Shot("35-hub-ready"); Check("the card offers the update", Named("HubUpdateButton").IsEffectivelyVisible && m.UpdateCount == 4); w.MouseDown(new Point(900, 500), MouseButton.Left); w.MouseUp(new Point(900, 500), MouseButton.Left); Pump(0.3); Check("a click beside the card closes it", !m.HubCardOpen && !w.Hub.PageOpen);
        Shot("36-many"); Check("several updates: the Hub's button stands out", Named("HubChipReady").IsEffectivelyVisible && !Named("HubChip").IsEffectivelyVisible); Panel("37-many-panel");
        foreach (var s in new[] { "downloading", "restarting", "offline", "failed" }) { m.TestHubState(s); Shot("38-hub-" + s); } m.TestHubState("checkfailed"); Shot("39-hub-checkfailed"); m.TestHubState("current"); m.HubCardOpen = false;
        w.ShowSettings(); Shot("40-settings"); Click(Find(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Creaps Hub " + HubInfo.Version))); Check("settings lead to the Hub's card", m.HubCardOpen); m.HubCardOpen = false;
        m.ShowTarget("Creaps.Tidy"); Pump(0.6); Shot("41-from-tidy"); Check("opened from Tidy: its page with what's new", w.Hub.PageOpen && m.Selected.Name == "Tidy" && m.WhatsNewTab); w.Hub.Back(false);
        var strip2 = new StackPanel { Spacing = 10 }; foreach (var dark in new[] { true, false }) { var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 24, Background = dark ? Avalonia.Media.Brushes.Black : Avalonia.Media.Brushes.White }; foreach (var n in new[] { 1, 3, 9, 10 }) foreach (var k in new[] { 1, 4 }) row.Children.Add(MenuBarPicture(n, k)); strip2.Children.Add(row); }
        var bw = new Window { Width = 760, Height = 190, Content = strip2 }; bw.Show(); Shot("42-menu-bar-badge", bw); bw.Close();
    }
}
#endif

using System.Security;
using System.Text.Json;

namespace Creaps.Hub;

/// <summary>~/Library/Application Support/Creaps/Hub/settings.json</summary>
public sealed class HubSettings
{
    /// <summary>"en", "tr", or null: the Mac's language.</summary>
    public string Language { get; set; }
    /// <summary>Closing the window keeps the Hub in the menu bar.</summary>
    public bool KeepInMenuBar { get; set; }
    /// <summary>"Creaps.Tidy 0.0.11": versions seen running, so the "allow this app" explanation isn't shown for them.</summary>
    public HashSet<string> Allowed { get; set; } = new();
    public bool PlaceHintShown { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }

    public static HubSettings Current { get; private set; } = new();
    static string FilePath => Path.Combine(Paths.Root, "settings.json");

    public static void Load()
    {
        try { if (File.Exists(FilePath)) Current = JsonSerializer.Deserialize<HubSettings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) { Log.Write("settings: " + e.Message); Current = new(); }
        Current.Allowed ??= new();
    }

    public void Save()
    {
        try
        {
            var tmp = Path.Combine(Paths.Dir(Paths.Root), "settings.json.new");
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) { Log.Write("settings: " + e.Message); }
    }
}

/// <summary>"Start at login": a launch agent in the user's Library, written and removed only by this switch.</summary>
public static class LoginItem
{
    static string PlistPath => Path.Combine(Sys.Library, "LaunchAgents", SelfUpdate.Id + ".plist");

    /// <summary>Only from an Applications folder: a path inside Downloads or a disk image wouldn't last.</summary>
    public static bool Possible => SelfUpdate.Bundle != null;
    public static bool On => File.Exists(PlistPath);

    /// <summary>
    /// Opened with "open", as the user would: a program launchd starts itself is a job of launchd, which ends its helpers (the
    /// update script) together with it. AbandonProcessGroup says the same once more.
    /// </summary>
    public static string Plist(string bundle) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict>
          <key>Label</key><string>{SelfUpdate.Id}</string>
          <key>ProgramArguments</key><array><string>/usr/bin/open</string><string>-g</string><string>-a</string><string>{SecurityElement.Escape(bundle)}</string><string>--args</string><string>--minimized</string></array>
          <key>RunAtLoad</key><true/>
          <key>AbandonProcessGroup</key><true/>
          <key>AssociatedBundleIdentifiers</key><string>{SelfUpdate.Id}</string>
          <key>ProcessType</key><string>Interactive</string>
        </dict></plist>
        """;

    public static void Set(bool on)
    {
        try
        {
            if (!on) { File.Delete(PlistPath); return; }
            if (SelfUpdate.Bundle is not { } bundle) return;
            Directory.CreateDirectory(Path.GetDirectoryName(PlistPath));
            File.WriteAllText(PlistPath, Plist(bundle));
            // it may have been switched off for launchd earlier (System Settings, Tidy)
            Task.Run(() => Sys.Tool("/bin/launchctl", 10_000, "enable", "gui/" + Native.getuid() + "/" + SelfUpdate.Id));
        }
        catch (Exception e) { Log.Write("start at login: " + e.Message); }
    }

    /// <summary>At every start: an existing entry follows the Hub to its place.</summary>
    public static void AtStart()
    {
        try { if (SelfUpdate.Bundle is { } b && On && File.ReadAllText(PlistPath) != Plist(b)) File.WriteAllText(PlistPath, Plist(b)); }
        catch (Exception e) { Log.Write("start at login: " + e.Message); }
    }
}

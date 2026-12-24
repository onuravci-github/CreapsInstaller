using Avalonia;
using Avalonia.Media;

namespace Creaps.Hub;

/// <summary>
/// CreapsHub              the Hub
///   --minimized          only the menu bar icon (start at login)
///   --show=Creaps.Tidy   show this app's update ("hub": the Hub's own); creapshub://show/Creaps.Tidy does the same, also when it is open
///   --updated, --update-failed   internal: started again by its own update
/// Test builds: --enginetest, --shots, --livetest (MacTests.cs)
/// </summary>
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("CREAPS_DATA_DIR") is { Length: > 0 } data) Paths.Root = Path.GetFullPath(data);
#if LOCAL_TESTS
        if (args.FirstOrDefault(a => a.StartsWith("--data=")) is { } own) Paths.Root = own["--data=".Length..];   // opened by the live test: "open" passes no environment
        if (args.FirstOrDefault(a => a.StartsWith("--api=http://localhost:")) is { } api) Creaps.Updates.UpdateCheck.ApiBase = Creaps.Updates.UpdateCheck.DownloadBase = api["--api=".Length..];
        Sys.TestAllowed = args.Contains("--test-allowed");
#endif
        HubSettings.Load();
        if (HubSettings.Current.Language is "en" or "tr") L.Lang = HubSettings.Current.Language;
#if LOCAL_TESTS
        if (Environment.GetEnvironmentVariable("CREAPS_LANG") is "en" or "tr") L.Lang = Environment.GetEnvironmentVariable("CREAPS_LANG");
        if (MacTests.TryRun(args, out int code)) return code;
#endif
        using var single = Single.Take(Paths.Root, () => Notify.Ui(App.OpenHub), args.Contains("--updated") || args.Contains("--update-failed") ? TimeSpan.FromSeconds(20) : default);
        if (single == null) return 0;
        return AppBuilder.Configure<App>().UsePlatformDetect().WithHubFont().With(new MacOSPlatformOptions { ShowInDock = !args.Contains("--minimized") }).StartWithClassicDesktopLifetime(args);
    }

    /// <summary>Inter everywhere, also in the pictures of the self-tests, so they show what a Mac shows.</summary>
    public static AppBuilder WithHubFont(this AppBuilder b) => b.WithInterFont().With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });
}

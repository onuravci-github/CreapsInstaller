namespace Creaps.Hub;

/// <summary>A question or an explanation shown over the window.</summary>
public sealed class HubDialog : Notify
{
    public string Title { get; init; }
    public string Text { get; init; }
    /// <summary>Numbered lines under the text.</summary>
    public string[] Steps { get; init; } = Array.Empty<string>();
    public string Note { get; init; }
    public string Check { get; init; }
    public bool Checked { get; set; }
    /// <summary>Buttons, the main one last. A button that returns true closes the dialog.</summary>
    public List<(string text, string kind, Func<bool> run)> Buttons { get; } = new();
    public object Tag { get; init; }
}

/// <summary>The Mac side of the Hub: opening and removing apps, putting packages in place, updating the Hub.
/// (The Windows side is Core\Model.Windows.cs.)</summary>
public sealed partial class HubModel
{
    HubDialog dialog;
    public HubDialog Dialog { get => dialog; set { dialog = value; Raise(nameof(Dialog)); } }

    /// <summary>The user asked for the check: say what it found.</summary>
    partial void OnCheckAsked() => answerCheck = true;
    bool answerCheck;

    partial void OnChecked()
    {
        if (!answerCheck) return;
        answerCheck = false;
        int n = Apps.Count(a => a.HasUpdate);
        if (n > 0) ShowNotice(n == 1 ? L.Get("check.one") : L.F("check.many", n));
        else if (offline || Apps.Any(a => a.CheckResult == Releases.Result.Failed)) ShowNotice(L.Get("mac.unknown"));
        else if (HasHubUpdate) ShowNotice(HubUpdateText);
        else ShowNotice(L.Get("check.none"));
    }

    /// <summary>Asked by the user: always answers, also when a check is already running.</summary>
    public void CheckNow()
    {
        if (checking) { answerCheck = true; ShowNotice(L.Get("checkingNow")); } else CheckAllCommand.Execute(null);
    }

    static (string, string, Func<bool>) CloseButton(string key = "close") => (L.Get(key), "", () => true);

    // ---------------- Open ----------------

    public void Open(AppItem a)
    {
        if (a.Installed?.Exe == null) return;
        if (a.Installed.NeedsApproval && !HubSettings.Current.Allowed.Contains(AllowedKey(a))) { ShowApproval(a); return; }
        a.Message = null; a.MessageIsError = false;
        var bundle = a.Installed.Exe;
        Log.Write("open: " + bundle);
        Task.Run(() => { if (!Sys.Open(bundle)) Ui(() => { a.MessageIsError = true; a.Message = L.Get("err.open"); RefreshInstalled(); App.OpenHub(); }); });
    }

    /// <summary>The version and its download (every download has a mark of its own): installed again, macOS asks again.</summary>
    static string AllowedKey(AppItem a) => (a.C.Id + " " + a.Installed.Version + " " + a.Installed.Mark?.Split(';')[^1]).Trim();

    /// <summary>macOS stops the first opening of an app without a paid Apple certificate. The Hub explains how the user allows it.</summary>
    public void ShowApproval(AppItem a)
    {
        var bundle = a.Installed.Exe;
        var d = new HubDialog
        {
            Title = L.F("allow.title", a.Name), Text = L.Get("allow.text"), Tag = a,
            // a version allowed before: this is an update, and unsigned updates lose their privacy permissions
            Note = L.Get(HubSettings.Current.Allowed.Any(x => x.StartsWith(a.C.Id + " ", StringComparison.Ordinal)) ? "allow.again" : "allow.note"),
            Steps = new[] { L.F("allow.step1", a.Name), L.Get("allow.step2"), L.F("allow.step3", a.Name) },
        };
        d.Buttons.Add(CloseButton());
        d.Buttons.Add((L.Get("allow.settings"), "", () => { Task.Run(() => Sys.OpenSecuritySettings()); return false; }));
        d.Buttons.Add((L.F("openApp", a.Name), "primary", () => { Log.Write("open: first time " + bundle); Task.Run(() => Sys.Open(bundle)); return false; }));
        Dialog = d;
        watchUninstallUntil = DateTime.UtcNow.AddMinutes(15);   // the app list is read again every few seconds meanwhile
        // once it runs, the user has allowed it: the explanation goes away by itself
        Task.Run(async () =>
        {
            for (int i = 0; i < 900 && Dialog == d; i++)
            {
                await Task.Delay(1000);
                // the process of a blocked app may exist while macOS shows its warning: it must really have started
                if (!Restart.HasStarted(bundle)) continue;
                Ui(() =>
                {
                    if (a.Installed != null) { HubSettings.Current.Allowed.Add(AllowedKey(a)); HubSettings.Current.Save(); }
                    if (Dialog == d) { Dialog = null; ShowNotice(L.F("allow.done", a.Name)); }
                    a.Message = null; RefreshInstalled();
                });
                return;
            }
        });
    }

    public void OpenFolder(AppItem a) { if (a.Installed?.Exe is string b) Task.Run(() => Sys.Reveal(b)); }

    // ---------------- Remove ----------------

    public void Uninstall(AppItem a)
    {
        if (a.Installed == null || a.Busy) return;
        var d = new HubDialog { Title = L.F("remove.title", a.Name), Text = L.F("remove.text", a.Name), Check = L.Get("remove.data"), Note = L.Get("remove.note"), Tag = a };
        d.Buttons.Add(CloseButton("cancel"));
        d.Buttons.Add((L.Get("remove.button"), "danger", () => { _ = Remove(a, d.Checked); return true; }));
        Dialog = d;
    }

    public async Task Remove(AppItem a, bool withData)
    {
        if (a.Installed == null || a.Busy) return;
        var bundle = a.Installed.Exe; var id = a.C.Id;
        a.Message = null; a.MessageIsError = false; a.Phase = Phase.Removing; RaiseCounts();
        var error = await Task.Run(() => RemoveFiles(bundle, id, withData));
        a.Phase = Phase.None;
        if (error != null) { a.MessageIsError = true; a.Message = error; }
        RefreshInstalled();
        if (error == null) ShowNotice(L.F(withData ? "remove.doneData" : "remove.done", a.Name));
    }

    /// <summary>Null when removed, otherwise a text for the user.</summary>
    static string RemoveFiles(string bundle, string id, bool withData)
    {
        try
        {
            // looked at again right before: only our own app, only in an Applications folder
            if (!Sys.AppFolders.Contains(Path.GetDirectoryName(bundle)) || AppBundle.Read(bundle)?.Id != id) return L.Get("err.remove");
            if (!Restart.Close(bundle)) return L.Get("err.stillOpen");
            var why = Sys.Trash(bundle);
            if (why != null) { Log.Write("remove: " + bundle + ": " + why); return L.Get("err.remove"); }
            Log.Write("remove: " + bundle + " to the Trash");
            var login = Path.Combine(Sys.Library, "LaunchAgents", id + ".plist");
            try { if (File.Exists(login)) File.Delete(login); } catch (Exception e) { Log.Write("remove: " + login + ": " + e.Message); }
            if (!withData) return null;
            bool left = false;
            foreach (var d in DataFolders(id).Where(Directory.Exists))
                if (Sys.Trash(d) is string w) { left = true; Log.Write("remove: " + d + ": " + w); } else Log.Write("remove: " + d + " to the Trash");
            return left ? L.Get("err.removeData") : null;
        }
        catch (Exception e) { Log.Write("remove: " + e); return L.Get("err.remove"); }
    }

    /// <summary>~/Library/Application Support/Creaps/Tidy and ~/Library/Caches/Creaps.Tidy.</summary>
    public static string[] DataFolders(string id) => new[]
    {
        Path.Combine(Sys.Library, "Application Support", "Creaps", id["Creaps.".Length..]), Path.Combine(Sys.Library, "Caches", id),
    };

    // ---------------- Packages ----------------

    /// <summary>Is there a place to put it, and is the place ours? Says why not.</summary>
    async Task<bool> CanInstall(AppItem a)
    {
        var id = a.C.Id; var dir = a.Installed?.Dir;
        try { await Task.Run(() => MacInstaller.Place(id, id["Creaps.".Length..], dir)); return true; }
        catch (InstallException e) { Log.Write("install: " + a.Name + ": " + e.Message); Fail(a, L.Get(e.Key)); return false; }
    }

    async Task RunSetups(List<(AppItem app, SetupJob job)> jobs)
    {
        runnerActive = true;
        try { foreach (var (a, j) in jobs) await Install(a, j); }
        finally { runnerActive = false; }
    }

    async Task Install(AppItem a, SetupJob job)
    {
        a.Phase = Phase.Installing;
        var id = a.C.Id; var name = id["Creaps.".Length..]; var current = a.Installed;
        MacInstaller.Staged staged = null; List<Restart.Running> running = null; string error = null;
        try
        {
            await Task.Run(() =>
            {
                staged = MacInstaller.Stage(job.File, id, name, job.Version, current?.Dir);
                if (Directory.Exists(staged.Target))
                {
                    running = Restart.Snapshot(staged.Target);
                    if (running is not { Count: 0 } && !Restart.Close(staged.Target)) throw new InstallException("err.stillOpen", "the app is still open");
                }
                MacInstaller.Swap(staged, id);
            });
        }
        catch (Exception e)
        {
            Log.Write("install: " + a.Name + " failed: " + e.Message);
            staged?.Discard();
            error = (e as InstallException)?.Key ?? "err.replace";
            if (error == "err.appmanagement") ShowAppManagement(a);
        }
        TryDelete(Path.GetDirectoryName(job.File));
        a.Installed = InstalledInfo.Find(id);
        a.Progress = 0;
        if (error != null) Fail(a, L.Get(error));
        else
        {
            bool ask = a.Installed?.NeedsApproval == true;
            a.MessageIsError = false;
            a.Message = a.WasInstalled ? L.F(ask ? "done.updatedAllow" : "done.updated", job.Version) : L.Get(ask ? "done.installedAllow" : "done.installed");
            a.Phase = Phase.None;
            if (running is { Count: > 0 })
            {
                // it was open: open it again, unless macOS would stop it (then the user opens it, with the explanation)
                if (!ask) { var b = a.Installed?.Exe; if (b != null) Relaunching = Task.Run(() => Restart.Relaunch(running, b)); }
                else ShowNotice(L.F("done.closedForUpdate", a.Name));
            }
        }
        // the app was closed but not replaced: open the old one again
        if (error != null && error != "err.stillOpen" && running is { Count: > 0 } && a.Installed?.Exe is string old)
            Relaunching = Task.Run(() => { if (!Restart.IsRunning(old)) Restart.Relaunch(running, old); });
        RaiseCounts();
    }

    /// <summary>The last "open the updated app again" (tests wait for it).</summary>
    public Task Relaunching = Task.CompletedTask;

    void ShowAppManagement(AppItem a)
    {
        var d = new HubDialog { Title = L.Get("manage.title"), Text = L.F("manage.text", a.Name), Steps = new[] { L.Get("manage.step1"), L.Get("manage.step2") }, Tag = a };
        d.Buttons.Add(CloseButton());
        d.Buttons.Add((L.Get("allow.settings"), "primary", () => { Task.Run(() => Sys.OpenSecuritySettings(appManagement: true)); return false; }));
        Dialog = d;
    }

    /// <summary>The script couldn't replace the Hub; the old one is running again.</summary>
    public void ShowUpdateFailed()
    {
        Log.Write("hub: the new version couldn't be put in place");
        var d = new HubDialog { Title = L.Get("hubFailed.title"), Text = L.Get("hubFailed.text"), Steps = new[] { L.Get("manage.step1"), L.Get("manage.step2") } };
        d.Buttons.Add(CloseButton());
        d.Buttons.Add((L.Get("allow.settings"), "primary", () => { Task.Run(() => Sys.OpenSecuritySettings(appManagement: true)); return false; }));
        Dialog = d;
    }

    // ---------------- The Hub's own update ----------------

    void ApplyHubUpdate()
    {
        if (IsBusy) { ShowNotice(L.Get("closeBusy")); return; }
        if (!SelfUpdate.CanUpdate) { ShowNotInApplications(); return; }
        var f = hubUpdate;
        var d = new HubDialog
        {
            Title = L.F("hubUpdate.title", f.Version), Text = L.Get("hubUpdate.text"), Note = L.Get("allow.note"),
            Steps = new[] { L.Get("hubUpdate.step1"), L.Get("allow.step2"), L.F("allow.step3", "Creaps Hub") },
        };
        d.Buttons.Add(CloseButton("later"));
        d.Buttons.Add((L.Get("update"), "primary", () => { DownloadHubUpdate(f); return true; }));
        Dialog = d;
    }

    void DownloadHubUpdate(SelfUpdate.Found f)
    {
        if (IsBusy) { ShowNotice(L.Get("closeBusy")); return; }   // an install was started while the question was open
        hubUpdating = true; RaiseAll();
        Task.Run(() =>
        {
            var error = SelfUpdate.Apply(f);
            Ui(() =>
            {
                hubUpdating = false; RaiseAll();
                if (error == null) App.Quit(); else ShowNotice(L.Get(error));
            });
        });
    }

    public void ShowNotInApplications()
    {
        var d = new HubDialog { Title = L.Get("place.title"), Text = L.Get("place.text"), Steps = new[] { L.Get("place.step2"), L.Get("place.step3") } };
        d.Buttons.Add(CloseButton("later"));
        d.Buttons.Add((L.Get("place.show"), "primary", () => { Task.Run(() => { if (SelfUpdate.Running is { } b) Sys.Reveal(Native.OriginalPlace(b)); Ui(App.Quit); }); return true; }));
        Dialog = d;
    }
}

public sealed partial class AppItem
{
    /// <summary>There is something to install or open: an app that isn't on Mac yet has no buttons.</summary>
    public bool CanAct => installed != null || release != null;
    public bool ShowActions => CanAct && !Busy;
    public string BackTip => L.Get("back.tip");

    /// <summary>The latest release is only for the other kind of Mac: said clearly, never installed.</summary>
    string OtherMacText
    {
        get
        {
            var v = Releases.OtherMac.GetValueOrDefault(C.Repo);
            if (v == null || installed != null && Creaps.Updates.UpdateCheck.CompareVersions(v, installed.Version) <= 0) return null;
            string kind = MacPackages.Arch == "arm64" ? "intel" : "silicon";
            return installed == null ? L.Get("only." + kind) : L.F("only.new." + kind, installed.Version, v);
        }
    }
}

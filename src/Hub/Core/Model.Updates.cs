using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Creaps.Updates;

namespace Creaps.Hub
{
    /// <summary>
    /// What is waiting to be updated (both systems): the number for the red badges, when to look again, the Hub's own update with
    /// everything its card shows, and what to show when an app opened the Hub.
    /// </summary>
    public sealed partial class HubModel
    {
        // ---------------- The number on the badges ----------------

        /// <summary>Installed apps with a newer version, plus the Hub itself. An app counts until its update is really in place.</summary>
        public int UpdateCount => Apps.Count(a => a.IsOutdated) + (hubUpdate != null ? 1 : 0);
        /// <summary>The number or the language changed: badges, tray and Dock follow.</summary>
        public event Action UpdatesChanged;
        string updatesKey;

        void RaiseUpdates()
        {
            var key = UpdateCount + " " + (hubUpdate?.Version ?? "") + " " + L.Lang;
            if (key == updatesKey) return;
            if (updatesKey?.Split(' ')[0] != key.Split(' ')[0]) Log.Write("updates waiting: " + UpdateCount);
            updatesKey = key;
            UpdatesChanged?.Invoke();
        }

        /// <summary>"3", at most "9+": more does not fit into a badge.</summary>
        public static string BadgeNumber(int n) => n <= 0 ? "" : n > 9 ? "9+" : n.ToString();
        public string HubBadge => BadgeNumber(1);

        /// <summary>"3 updates are ready", or the Hub's version when only that waits. Empty when nothing does.</summary>
        public string UpdatesText { get { int n = UpdateCount; return n == 0 ? "" : n > 1 ? L.F("updates.many", n) : hubUpdate != null ? L.F("hubUpdate", hubUpdate.Version) : L.Get("updates.one"); } }

        /// <summary>The line at the bottom of the tray or menu bar panel.</summary>
        public string PanelUpdateText { get { int n = UpdateCount; return n > 1 ? L.F("flyout.updates", n) : hubUpdate != null ? L.F("flyout.hub", hubUpdate.Version) : L.Get("flyout.update1"); } }

        // ---------------- When to look again ----------------

        DateTime lastCheckAll;
        /// <summary>GitHub allows 60 questions an hour without an account; one round is nine (eight apps and the Hub).</summary>
        static readonly TimeSpan CheckEvery = TimeSpan.FromHours(3);
        /// <summary>Without a connection nothing reaches GitHub: soon again (a laptop that just woke up).</summary>
        static readonly TimeSpan CheckAgainOffline = TimeSpan.FromMinutes(10);

        public DateTime NextCheck => lastCheckAll + (WasOffline ? CheckAgainOffline : CheckEvery);
        bool WasOffline => hubResult == Releases.Result.Offline || Apps.Any(a => a.CheckResult == Releases.Result.Offline);

        /// <summary>Every two minutes, also in the tray.</summary>
        public void LookAgain(DateTime now)
        {
            if (IsBusy || hubUpdating || Checking) return;
            if (UpdateCount > 0) RefreshInstalled();   // an app may have updated itself meanwhile: its badge goes away
            if (now >= NextCheck) CheckAll();
        }

        /// <summary>Apps' releases and the Hub's own update.</summary>
        public void CheckAll()
        {
            lastCheckAll = DateTime.UtcNow;
            CheckReleases();
            CheckHub();
        }

        /// <summary>Back from the tray: check again if the last check is over 30 minutes old.</summary>
        public void CheckIfStale() { if ((DateTime.UtcNow - lastCheckAll).TotalMinutes > 30 && !IsBusy) CheckAll(); }

        bool answerCheck;
        /// <summary>Asked by the user: always says what it found, also when a check is already running.</summary>
        public void CheckNow()
        {
            answerCheck = true;
            ShowNotice(L.Get("checkingNow"));
            if (!Checking && !hubUpdating) CheckAll();
        }

        /// <summary>The apps' releases or the Hub's own have been read; once both are there, whoever waits gets the answer.</summary>
        void CheckDone()
        {
            if (Checking) return;
            ShowTargetNow();
            if (!answerCheck) return;
            answerCheck = false;
            bool Is(Releases.Result r) => hubResult == r || Apps.Any(a => a.CheckResult == r);
            ShowNotice(UpdateCount > 0 ? UpdatesText + "." : Is(Releases.Result.Offline) ? L.Get("check.offline") : Is(Releases.Result.RateLimited) ? L.Get("err.ratelimit")
                : Is(Releases.Result.Failed) || hubResult == Releases.Result.NotFound ? L.Get("check.unknown") : L.Get("check.none"));
        }

        // ---------------- The Hub's own update ----------------

        SelfUpdate.Found hubUpdate; bool hubUpdating, hubChecking, hubRestarting; string hubError; double hubProgress;
        Releases.Result? hubResult; DateTime hubCheckedAt;

        void CheckHub()
        {
            if (hubChecking || hubUpdating) return;
            hubChecking = true; RaiseHub();
            Task.Run(() =>
            {
                var result = Releases.Result.Failed; SelfUpdate.Found f = null;
                try { f = SelfUpdate.Check(Catalog.HubRepo, out result); } catch (Exception e) { Log.Write("hub: check: " + e.Message); }
                Ui(() =>
                {
                    hubChecking = false; hubResult = result;
                    // a check that failed says nothing about an update that is already known
                    if (result == Releases.Result.Ok && !hubUpdating) { hubUpdate = f; hubError = null; hubCheckedAt = DateTime.Now; }
                    RaiseHub(); CheckDone();
                });
            });
        }

        void RaiseHub() { RaiseAll(); RaiseUpdates(); }

        public bool HasHubUpdate => hubUpdate != null;
        public bool HubUpdating => hubUpdating;
        /// <summary>The Hub is the latest one (as far as the last check knows).</summary>
        public bool HubIsCurrent => hubUpdate == null && hubResult == Releases.Result.Ok;
        /// <summary>The button beside the logo: always there, so the Hub's own version has a place.</summary>
        public string HubChipText => hubUpdating ? L.Get("hubUpdating") : hubUpdate != null ? L.F("hubUpdate", hubUpdate.Version) : L.F("hub.chip", HubInfo.Version);
        public bool HubChipQuiet => !HasHubUpdate;
        public string HubChipTip => HasHubUpdate ? L.Get("hub.tipReady") : L.Get("hub.tip");

        bool hubCardOpen;
        /// <summary>The small card with the Hub's version, its update and what is going on.</summary>
        public bool HubCardOpen { get => hubCardOpen; set { if (hubCardOpen == value) return; hubCardOpen = value; Raise(nameof(HubCardOpen)); } }

        public string HubTitle => "Creaps Hub";
        public string HubVersionText => L.F("hub.version", HubInfo.Version);
        public string HubStatus =>
            hubRestarting ? L.Get("hub.restarting") :
            hubUpdating ? L.F("hub.downloading", hubUpdate?.Version, (int)(hubProgress * 100)) :
            hubError != null ? L.Get(hubError) :
            hubUpdate != null ? L.F("hubUpdate", hubUpdate.Version) + "." :
            hubChecking || hubResult == null ? L.Get("checkingNow") :
            hubResult == Releases.Result.Ok ? L.Get("hub.current") :
            hubResult == Releases.Result.Offline ? L.Get("check.offline") :
            hubResult == Releases.Result.RateLimited ? L.Get("err.ratelimit") : L.Get("check.unknown");
        /// <summary>The smaller line under it.</summary>
        public string HubDetail =>
            hubUpdating ? L.Get("hub.how") :
            hubError != null ? L.F("hub.still", HubInfo.Version) :
            hubUpdate != null ? L.Get("hub.how") :
            HubIsCurrent && !hubChecking ? L.F("hub.checkedAt", hubCheckedAt.ToString("HH:mm")) : "";
        public bool HasHubDetail => HubDetail.Length > 0;
        public bool HubFailed => hubError != null;
        /// <summary>The green tick: checked, and nothing newer.</summary>
        public bool HubShowsTick => HubIsCurrent && !hubChecking && !hubUpdating;
        public double HubProgress => hubProgress;
        /// <summary>The first lines of the new version's release notes.</summary>
        public List<string> HubNotes => hubUpdate == null || hubUpdating ? new List<string>() : hubUpdate.Info.Notes().Take(4).ToList();
        public bool HasHubNotes => HubNotes.Count > 0;
        public string HubNotesTitle => L.Get("whatsnew");

        public string HubActionText => hubUpdate == null ? L.Get("tray.check") : hubError != null ? L.Get("again") : L.Get("update");
        public bool HubCanUpdate => hubUpdate != null && !hubUpdating;
        public bool HubCanCheck => hubUpdate == null;
        public string HubLaterText => L.Get("later");

        Command hubCardCommand, hubCheckCommand, hubUpdateCommand, hubCloseCommand;
        public Command HubCardCommand => hubCardCommand ?? (hubCardCommand = new Command(_ => HubCardOpen = !HubCardOpen));
        public Command HubCloseCommand => hubCloseCommand ?? (hubCloseCommand = new Command(_ => HubCardOpen = false));
        public Command HubCheckCommand => hubCheckCommand ?? (hubCheckCommand = new Command(_ => CheckHub(), () => !hubChecking && !hubUpdating));
        public Command HubUpdateCommand => hubUpdateCommand ?? (hubUpdateCommand = new Command(_ => ApplyHubUpdate(), () => HubCanUpdate));

        /// <summary>Downloads the new Hub and puts it in place; close: ends this one so the new one can take over.</summary>
        void RunHubUpdate(SelfUpdate.Found f, Action close)
        {
            hubUpdating = true; hubRestarting = false; hubError = null; hubProgress = 0; HubCardOpen = true;
            RaiseHub();
            Task.Run(() =>
            {
                var error = SelfUpdate.Apply(f, (got, total) => Ui(() =>
                {
                    if (total <= 0) return;
                    hubProgress = Math.Min(1, (double)got / total);
                    Raise(nameof(HubProgress)); Raise(nameof(HubStatus));
                }));
                Ui(() =>
                {
                    if (error == null) { hubRestarting = true; RaiseHub(); close(); return; }
                    hubUpdating = false; hubError = error; HubCardOpen = true; RaiseHub();
                });
            });
        }

#if LOCAL_TESTS || TEST_HOOKS
        /// <summary>Pictures: the card while it downloads, while the new Hub opens, after a failure. "ready", "current": a made-up check.</summary>
        public void TestHubState(string s)
        {
            if (s == "current") { hubUpdate = null; hubResult = Releases.Result.Ok; hubCheckedAt = DateTime.Now; }
            if (s == "ready") { hubUpdate = new SelfUpdate.Found { Version = "0.9.0", Url = "x", ShaUrl = "x", Info = new ReleaseInfo { NotesEn = "- A red badge with the number of waiting updates.\n- The Hub's own version and update have a place of their own.", NotesTr = "- Bekleyen güncelleme sayısını gösteren kırmızı rozet.\n- Hub'ın kendi sürümü ve güncellemesi için ayrı bir yer." } }; hubResult = Releases.Result.Ok; }
            hubUpdating = s == "downloading" || s == "restarting"; hubRestarting = s == "restarting"; hubProgress = hubRestarting ? 1 : hubUpdating ? 0.42 : 0;
            hubError = s == "offline" ? "err.offline" : s == "failed" ? "err.hub" : null;
            if (s == "checkfailed") { hubUpdate = null; hubResult = Releases.Result.Offline; }
            HubCardOpen = true; RaiseHub();
        }
#endif

        // ---------------- Update all: the apps first, the Hub last ----------------

        List<AppItem> beforeHub;

        void UpdateAll()
        {
            var apps = Apps.Where(a => a.HasUpdate).ToList();
            beforeHub = hubUpdate != null && !hubUpdating ? apps : null;
            if (apps.Count > 0) Install(apps); else HubAfterApps();
        }

        /// <summary>The apps are done. The Hub closes for its own update, so only when nothing went wrong that the user should read first.</summary>
        async void HubAfterApps()
        {
            var apps = beforeHub; beforeHub = null;
            if (apps == null || hubUpdate == null || apps.Any(a => a.IsOutdated || a.MessageIsError)) return;
            await Relaunching;
            if (!IsBusy) ApplyHubUpdate();
        }

        // ---------------- Opened from an app ----------------

        string target; DateTime targetUntil;

        /// <summary>
        /// An app opened the Hub (its "Creaps Hub" button): its own update is shown, else the Hub's. "hub": the Hub's card.
        /// what: an app's id ("Creaps.Tidy") or the program that started the Hub (a path inside an app's folder).
        /// </summary>
        public void ShowTarget(string what)
        {
            if (string.IsNullOrWhiteSpace(what)) return;
            what = what.Trim();
            if (what.Equals("hub", StringComparison.OrdinalIgnoreCase)) { Log.Write("opened for the Hub's own update"); HubCardOpen = true; return; }
            var app = Apps.FirstOrDefault(a => a.C.Id.Equals(what, StringComparison.OrdinalIgnoreCase) || a.Name.Equals(what, StringComparison.OrdinalIgnoreCase) || Inside(what, a.Installed?.Dir));
            if (app == null) return;
            Log.Write("opened from " + app.Name);
            target = app.C.Id; targetUntil = DateTime.UtcNow.AddSeconds(20);
            // the app may know of a version that came out after the Hub's last look
            if (!app.IsOutdated && !Checking && !IsBusy && !hubUpdating && (DateTime.UtcNow - lastCheckAll).TotalMinutes > 2) CheckAll();
            ShowTargetNow();
        }

        static bool Inside(string file, string dir) =>
            !string.IsNullOrEmpty(dir) && file.StartsWith(dir.TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

        void ShowTargetNow()
        {
            if (target == null) return;
            var app = Apps.FirstOrDefault(a => a.C.Id == target);
            if (DateTime.UtcNow > targetUntil) target = null;   // the user is somewhere else by now
            else if (app?.IsOutdated == true) { target = null; HubCardOpen = false; ShowWhatsNew(app); }
            else if (!Checking) { target = null; if (hubUpdate != null) HubCardOpen = true; }
        }
    }
}

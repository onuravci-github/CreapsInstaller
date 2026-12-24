using System;
using System.Collections.Generic;
using System.Globalization;

namespace Creaps.Hub
{
    /// <summary>The Hub's English and Turkish texts. Language: Turkish when the system is Turkish, else English (switchable).</summary>
    public static class L
    {
        public static string Lang = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
        public static event Action Changed;
        public static void Set(string lang) { Lang = lang == "tr" ? "tr" : "en"; Changed?.Invoke(); }

        static readonly Dictionary<string, string[]> T = new Dictionary<string, string[]>
        {
            ["settings"] = new[] { "Settings", "Ayarlar" },
            ["autostart"] = new[] { "Start with Windows", "Windows açılınca başlat" },
            ["trayOnClose"] = new[] { "Close to tray", "Kapatınca tepsiye küçült" },
            ["tray.open"] = new[] { "Open Creaps Hub", "Creaps Hub'ı aç" },
            ["tray.updates"] = new[] { "Update all ({0})", "Tümünü güncelle ({0})" },
            ["tray.check"] = new[] { "Check for updates", "Güncellemeleri denetle" },
            ["checkingNow"] = new[] { "Checking for updates…", "Güncellemeler denetleniyor…" },
            ["done.cancelled"] = new[] { "Installation cancelled.", "Kurulum iptal edildi." },
            ["tray.exit"] = new[] { "Exit", "Çıkış" },
            ["installAll"] = new[] { "Install all", "Tümünü kur" },
            ["updateAll"] = new[] { "Update all ({0})", "Tümünü güncelle ({0})" },
            ["apps"] = new[] { "Apps", "Uygulamalar" },
            ["summary"] = new[] { "{0} apps  ·  {1} installed  ·  {2} updates", "{0} uygulama  ·  {1} kurulu  ·  {2} güncelleme" },
            ["summary1"] = new[] { "{0} apps  ·  {1} installed  ·  1 update", "{0} uygulama  ·  {1} kurulu  ·  1 güncelleme" },
            ["summary0"] = new[] { "{0} apps  ·  {1} installed  ·  all up to date", "{0} uygulama  ·  {1} kurulu  ·  hepsi güncel" },
            ["summaryNone"] = new[] { "{0} apps", "{0} uygulama" },
            ["offline"] = new[] { "  ·  offline, showing saved info", "  ·  çevrimdışı, kayıtlı bilgiler gösteriliyor" },
            ["checking"] = new[] { "  ·  checking for updates…", "  ·  güncellemeler denetleniyor…" },
            ["notInstalled"] = new[] { "Not installed", "Kurulu değil" },
            ["unavailable"] = new[] { "Not available yet", "Henüz yayımlanmadı" },
            ["installed"] = new[] { "Installed · {0}", "Kurulu · {0}" },
            ["ready"] = new[] { "{0} ready", "{0} hazır" },
            ["install"] = new[] { "Install", "Kur" },
            ["update"] = new[] { "Update", "Güncelle" },
            ["open"] = new[] { "Open", "Aç" },
            ["queued"] = new[] { "Waiting…", "Sırada…" },
            ["downloading"] = new[] { "Downloading… {0}%", "İndiriliyor… %{0}" },
            ["verifying"] = new[] { "Checking the download…", "İndirilen dosya denetleniyor…" },
            ["permission"] = new[] { "Waiting for permission…", "İzin bekleniyor…" },
            ["installing"] = new[] { "Installing…", "Kuruluyor…" },
            ["removing"] = new[] { "Removing…", "Kaldırılıyor…" },
            ["cancel"] = new[] { "Cancel", "Vazgeç" },
            ["features"] = new[] { "Features", "Özellikler" },
            ["whatsnew"] = new[] { "What's new", "Yenilikler" },
            ["watch"] = new[] { "Watch video", "Tanıtım videosu" },
            ["back"] = new[] { "Apps", "Uygulamalar" },
            ["menu.whatsnew"] = new[] { "What's new", "Yenilikler" },
            ["menu.folder"] = new[] { "Open install folder", "Kurulum klasörünü aç" },
            ["menu.check"] = new[] { "Check for updates", "Güncellemeleri denetle" },
            ["menu.reinstall"] = new[] { "Repair (install again)", "Onar (yeniden kur)" },
            ["menu.uninstall"] = new[] { "Uninstall", "Kaldır" },
            ["whatsnewIn"] = new[] { "What's new in {0}", "{0} sürümünde neler var" },
            ["nonotes"] = new[] { "No release notes yet.", "Henüz sürüm notu yok." },
            ["version"] = new[] { "Version", "Sürüm" },
            ["size"] = new[] { "Download", "İndirme" },
            ["requires"] = new[] { "Requires", "Gereksinim" },
            ["requiresDefault"] = new[] { "Windows 10/11", "Windows 10/11" },
            ["upToDate"] = new[] { "Up to date", "Güncel" },
            ["hubUpdate"] = new[] { "Hub {0} is ready", "Hub {0} hazır" },
            ["hubUpdating"] = new[] { "Updating the Hub…", "Hub güncelleniyor…" },
            // What waits: badges, tooltips, answers to "Check for updates".
            ["updates.one"] = new[] { "1 update is ready", "1 güncelleme hazır" },
            ["updates.many"] = new[] { "{0} updates are ready", "{0} güncelleme hazır" },
            ["check.none"] = new[] { "Everything is up to date.", "Her şey güncel." },
            ["check.offline"] = new[] { "Couldn't check: no internet connection.", "Denetlenemedi: internet bağlantısı yok." },
            ["check.unknown"] = new[] { "Couldn't check. Try again later.", "Denetlenemedi. Sonra yeniden dene." },
            // The Hub's own card.
            ["hub.chip"] = new[] { "Hub {0}", "Hub {0}" },
            ["hub.tip"] = new[] { "Creaps Hub: version and updates", "Creaps Hub: sürüm ve güncelleme" },
            ["hub.tipReady"] = new[] { "A new Creaps Hub is ready", "Yeni Creaps Hub hazır" },
            ["hub.version"] = new[] { "Version {0}", "Sürüm {0}" },
            ["hub.current"] = new[] { "You have the latest Hub.", "Hub güncel, en yeni sürüm sende." },
            ["hub.checkedAt"] = new[] { "Last checked at {0}", "Son denetleme: {0}" },
            ["hub.downloading"] = new[] { "Downloading Hub {0}… {1}%", "Hub {0} indiriliyor… %{1}" },
            ["hub.restarting"] = new[] { "Opening the new Hub…", "Yeni Hub açılıyor…" },
            ["hub.how"] = new[] { "The Hub closes and opens again. Your apps keep running.", "Hub kapanıp yeniden açılır. Uygulamaların çalışmaya devam eder." },
            ["hub.still"] = new[] { "Nothing changed: Hub {0} keeps working.", "Bir şey değişmedi: Hub {0} çalışmaya devam ediyor." },
            ["hub.updated"] = new[] { "Creaps Hub is now {0}.", "Creaps Hub artık {0} sürümünde." },
            ["again"] = new[] { "Try again", "Yeniden dene" },
            ["later"] = new[] { "Later", "Sonra" },
            ["minimize"] = new[] { "Minimize", "Simge durumuna küçült" },
            ["close"] = new[] { "Close", "Kapat" },
            ["closeBusy"] = new[] { "Installation in progress: wait until it finishes.", "Kurulum sürüyor: bitmesini bekle." },
            // Errors, shown in place of the status line.
            ["err.offline"] = new[] { "No internet connection. Try again later.", "İnternet bağlantısı yok. Sonra yeniden dene." },
            ["err.download"] = new[] { "The download failed. Try again.", "İndirme başarısız oldu. Yeniden dene." },
            ["err.hash"] = new[] { "The download was damaged and was deleted. Try again.", "İndirilen dosya bozuktu, silindi. Yeniden dene." },
            ["err.declined"] = new[] { "Not installed: administrator permission was not given.", "Kurulmadı: yönetici izni verilmedi." },
            ["err.failed"] = new[] { "Installation failed (code {0}). Try again.", "Kurulum başarısız oldu (kod {0}). Yeniden dene." },
            ["err.cancelled"] = new[] { "Cancelled.", "İptal edildi." },
            ["err.open"] = new[] { "Couldn't start the app.", "Uygulama başlatılamadı." },
            ["err.ratelimit"] = new[] { "GitHub is busy right now. Try again in a few minutes.", "GitHub şu an yoğun. Birkaç dakika sonra yeniden dene." },
            ["err.hub"] = new[] { "Couldn't update the Hub. Try again later.", "Hub güncellenemedi. Sonra yeniden dene." },
            ["done.installed"] = new[] { "Installed.", "Kuruldu." },
            ["uninstall.ask"] = new[] { "Remove Creaps Hub from this PC?\n\nThe apps you installed with it stay.", "Creaps Hub bu bilgisayardan kaldırılsın mı?\n\nOnunla kurduğun uygulamalar kalır." },
            ["openApp"] = new[] { "Open {0}", "{0} uygulamasını aç" },
            ["flyout.openHub"] = new[] { "Open Hub", "Hub'ı aç" },
            ["flyout.none"] = new[] { "No Creaps apps installed yet. Open the Hub to add some.", "Henüz kurulu Creaps uygulaması yok. Eklemek için Hub'ı aç." },
            ["flyout.update1"] = new[] { "1 update ready · Update", "1 güncelleme hazır · Güncelle" },
            ["flyout.hub"] = new[] { "Hub {0} is ready · Update", "Hub {0} hazır · Güncelle" },
            ["flyout.updates"] = new[] { "{0} updates ready · Update", "{0} güncelleme hazır · Güncelle" },
            ["done.updated"] = new[] { "Updated to {0}.", "{0} sürümüne güncellendi." },
        };

        public static string Get(string k)
        {
#if MAC
            if (MacTexts.T.TryGetValue(k, out var m)) return m[Lang == "tr" ? 1 : 0];   // the Mac's own words on top
#endif
            return T.TryGetValue(k, out var v) ? v[Lang == "tr" ? 1 : 0] : k;
        }
        public static string F(string k, params object[] a) => string.Format(Get(k), a);

        /// <summary>Picks the current language from an {"en": .., "tr": ..} pair (English when missing).</summary>
        public static string Pick(Dictionary<string, string> d)
        {
            if (d == null) return "";
            if (d.TryGetValue(Lang, out var s) && !string.IsNullOrEmpty(s)) return s;
            return d.TryGetValue("en", out s) ? s : "";
        }

        public static string Size(long bytes)
        {
            if (bytes <= 0) return "—";
            double mb = bytes / 1048576.0;
            var c = CultureInfo.GetCultureInfo(Lang == "tr" ? "tr-TR" : "en-US");
            return mb >= 10 ? Math.Round(mb).ToString("0", c) + " MB" : mb >= 1 ? mb.ToString("0.0", c) + " MB" : Math.Max(1, Math.Round(bytes / 1024.0)).ToString("0", c) + " KB";
        }
    }
}

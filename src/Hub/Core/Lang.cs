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

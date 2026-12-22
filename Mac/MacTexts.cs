namespace Creaps.Hub;

/// <summary>Texts that only the Mac Hub has, or that say it in the Mac's words. They go on top of Core\Lang.cs.</summary>
public static class MacTexts
{
    public static readonly Dictionary<string, string[]> T = new()
    {
        ["autostart"] = new[] { "Start at login", "Oturum açınca başlat" },
        ["trayOnClose"] = new[] { "Keep in the menu bar when closed", "Kapatınca menü çubuğunda kalsın" },
        ["language"] = new[] { "Türkçe", "English" },
        ["settings.place"] = new[] { "Available once the Hub is in Applications", "Hub, Uygulamalar klasöründeyken açılabilir" },
        ["settings.why"] = new[] { "Why does macOS ask about the apps?", "macOS uygulamaları neden soruyor?" },
        ["flyout.quit"] = new[] { "Quit", "Çık" },
        ["flyout.update1"] = new[] { "1 update ready · Update", "1 güncelleme hazır · Güncelle" },
        ["tray.exit"] = new[] { "Quit Creaps Hub", "Creaps Hub'dan çık" },
        ["requiresDefault"] = new[] { "macOS 14 or later", "macOS 14 veya sonrası" },
        ["unavailable"] = new[] { "Not on Mac yet", "Henüz Mac'te yok" },
        ["mac.checking"] = new[] { "Checking…", "Denetleniyor…" },
        ["mac.unknown"] = new[] { "Couldn't check. Try again later.", "Denetlenemedi. Sonra yeniden dene." },
        ["only.intel"] = new[] { "Only for Intel Macs so far", "Şimdilik yalnız Intel Mac'ler için" },
        ["only.silicon"] = new[] { "Only for Apple Silicon Macs (M1 and later)", "Yalnız Apple Silicon Mac'ler için (M1 ve sonrası)" },
        ["only.new.intel"] = new[] { "Installed · {0}. {1} is only for Intel Macs.", "Kurulu · {0}. {1} yalnız Intel Mac'ler için." },
        ["only.new.silicon"] = new[] { "Installed · {0}. {1} is only for Apple Silicon.", "Kurulu · {0}. {1} yalnız Apple Silicon için." },
        ["check.none"] = new[] { "Everything is up to date.", "Her şey güncel." },
        ["check.one"] = new[] { "1 update is ready.", "1 güncelleme hazır." },
        ["check.many"] = new[] { "{0} updates are ready.", "{0} güncelleme hazır." },
        ["allow.again"] = new[]
        {
            "macOS asks once for each new version. If the app had permissions such as screen recording, macOS may have forgotten them: in Privacy & Security, remove it from that list and add it again.",
            "macOS her yeni sürümde bir kez sorar. Uygulamanın ekran kaydı gibi izinleri varsa macOS onları unutmuş olabilir: Gizlilik ve Güvenlik'te uygulamayı o listeden çıkarıp yeniden ekle.",
        },
        ["menu.folder"] = new[] { "Show in Finder", "Finder'da göster" },
        ["menu.allow"] = new[] { "How to allow it", "Nasıl izin verilir" },
        ["menu.uninstall"] = new[] { "Move to Trash…", "Çöp Sepeti'ne taşı…" },
        ["closeBusy"] = new[] { "An installation is in progress. Wait until it finishes.", "Kurulum sürüyor, bitmesini bekle." },
        ["back.tip"] = new[] { "All apps (⌘←)", "Tüm uygulamalar (⌘←)" },

        // the menu bar at the top of the screen
        ["bar.about"] = new[] { "About Creaps Hub", "Creaps Hub Hakkında" },
        ["bar.settings"] = new[] { "Settings…", "Ayarlar…" },
        ["bar.check"] = new[] { "Check for Updates…", "Güncellemeleri Denetle…" },
        ["bar.services"] = new[] { "Services", "Servisler" },
        ["bar.hide"] = new[] { "Hide Creaps Hub", "Creaps Hub'ı Gizle" },
        ["bar.hideOthers"] = new[] { "Hide Others", "Diğerlerini Gizle" },
        ["bar.showAll"] = new[] { "Show All", "Tümünü Göster" },
        ["bar.quit"] = new[] { "Quit Creaps Hub", "Creaps Hub'dan Çık" },
        ["bar.file"] = new[] { "File", "Dosya" },
        ["bar.close"] = new[] { "Close", "Kapat" },
        ["bar.window"] = new[] { "Window", "Pencere" },
        ["bar.minimize"] = new[] { "Minimize", "Küçült" },
        ["bar.zoom"] = new[] { "Zoom", "Büyüt" },

        ["later"] = new[] { "Later", "Sonra" },
        ["ok"] = new[] { "OK", "Tamam" },

        // first opening: macOS asks the user
        ["allow.title"] = new[] { "Allow {0} on this Mac", "{0} için bu Mac'te izin ver" },
        ["allow.text"] = new[]
        {
            "Creaps apps don't have a paid Apple certificate yet, so macOS stops them the first time and leaves the decision to you. The Hub doesn't go around this check.",
            "Creaps uygulamalarının henüz ücretli Apple sertifikası yok. Bu yüzden macOS ilk açılışta onları durdurur ve kararı sana bırakır. Hub bu denetimi atlatmaz.",
        },
        ["allow.step1"] = new[] { "Click \"Open {0}\" below. macOS shows a warning: choose Done, not Move to Trash.", "Aşağıdaki \"{0} uygulamasını aç\" düğmesine bas. macOS bir uyarı gösterir: Çöp Sepeti'ne Taşı'yı değil, Bitti'yi seç." },
        ["allow.step2"] = new[] { "Open System Settings, Privacy & Security, and scroll down to Security.", "Sistem Ayarları'nda Gizlilik ve Güvenlik'i aç, aşağıdaki Güvenlik bölümüne in." },
        ["allow.step3"] = new[] { "Click \"Open Anyway\" next to {0} and confirm with your password or Touch ID.", "{0} yazan satırdaki \"Yine de Aç\" düğmesine bas, parolanla ya da Touch ID ile onayla." },
        ["allow.note"] = new[] { "The button stays there for about an hour after the warning. macOS asks once for each new version.", "Düğme, uyarıdan sonra yaklaşık bir saat orada kalır. macOS her yeni sürümde bir kez sorar." },
        ["allow.settings"] = new[] { "Privacy & Security", "Gizlilik ve Güvenlik" },
        ["allow.done"] = new[] { "{0} is allowed and open.", "{0} için izin verildi, uygulama açık." },
        ["why.title"] = new[] { "Why macOS asks about Creaps apps", "macOS Creaps uygulamalarını neden soruyor?" },
        ["why.text"] = new[]
        {
            "macOS opens an app without questions only when its maker has a paid Apple certificate. Creaps apps are free and don't have one yet.\n\nThe Hub checks every download against the fingerprint published with it (SHA-256) and marks it as downloaded, as a browser does. The first time you open an app, macOS stops it and you decide:",
            "macOS bir uygulamayı ancak yapımcısının ücretli Apple sertifikası varsa sormadan açar. Creaps uygulamaları ücretsiz ve henüz sertifikaları yok.\n\nHub indirdiği her dosyayı yanında yayımlanan parmak iziyle (SHA-256) karşılaştırır ve tarayıcıların yaptığı gibi \"indirildi\" diye işaretler. Bir uygulamayı ilk açışında macOS onu durdurur, kararı sen verirsin:",
        },
        ["why.step1"] = new[] { "Open the app. macOS shows a warning: choose Done.", "Uygulamayı aç. macOS bir uyarı gösterir: Bitti'yi seç." },
        ["why.step3"] = new[] { "Click \"Open Anyway\" next to the app's name and confirm.", "Uygulamanın adının yanındaki \"Yine de Aç\" düğmesine bas ve onayla." },

        // macOS doesn't let one app replace another
        ["manage.title"] = new[] { "macOS didn't let the Hub replace the app", "macOS, Hub'ın uygulamayı değiştirmesine izin vermedi" },
        ["manage.text"] = new[] { "{0} is as it was. To let the Hub update your apps:", "{0} olduğu gibi duruyor. Hub'ın uygulamalarını güncelleyebilmesi için:" },
        ["manage.step1"] = new[] { "Open System Settings, Privacy & Security, App Management.", "Sistem Ayarları'nda Gizlilik ve Güvenlik, Uygulama Yönetimi bölümünü aç." },
        ["manage.step2"] = new[] { "Turn on Creaps Hub, then try the update again.", "Listede Creaps Hub'ın anahtarını aç, sonra güncellemeyi yeniden dene." },

        ["hubFailed.title"] = new[] { "The Hub couldn't be updated", "Hub güncellenemedi" },
        ["hubFailed.text"] = new[] { "The version you had is still here. macOS may not have allowed the change:", "Eski sürüm yerinde duruyor. macOS değişikliğe izin vermemiş olabilir:" },

        ["remove.title"] = new[] { "Remove {0}?", "{0} kaldırılsın mı?" },
        ["remove.text"] = new[] { "{0} is closed and moved to the Trash.", "{0} kapatılır ve Çöp Sepeti'ne taşınır." },
        ["remove.data"] = new[] { "Also move its settings and saved data to the Trash", "Ayarlarını ve kayıtlı verilerini de Çöp Sepeti'ne taşı" },
        ["remove.note"] = new[] { "Files you made with it stay where you saved them.", "Onunla yaptığın dosyalar kaydettiğin yerde kalır." },
        ["remove.button"] = new[] { "Move to Trash", "Çöp Sepeti'ne taşı" },
        ["remove.done"] = new[] { "{0} is in the Trash. Its settings were kept.", "{0} Çöp Sepeti'nde. Ayarları duruyor." },
        ["remove.doneData"] = new[] { "{0} and its data are in the Trash.", "{0} ve verileri Çöp Sepeti'nde." },

        ["hubUpdate.title"] = new[] { "Update Creaps Hub to {0}", "Creaps Hub'ı {0} sürümüne güncelle" },
        ["hubUpdate.text"] = new[]
        {
            "The Hub downloads the new version, closes and opens again. macOS checks a new version like a new download, so it asks once more:",
            "Hub yeni sürümü indirir, kapanır ve yeniden açılır. macOS yeni sürümü yeni bir indirme gibi denetler, bu yüzden bir kez daha sorar:",
        },
        ["hubUpdate.step1"] = new[] { "When macOS shows its warning, choose Done, not Move to Trash.", "macOS uyarı gösterince Çöp Sepeti'ne Taşı'yı değil, Bitti'yi seç." },
        ["hub.updated"] = new[] { "Creaps Hub is now {0}.", "Creaps Hub artık {0} sürümünde." },
        ["place.title"] = new[] { "Move Creaps Hub to Applications", "Creaps Hub'ı Uygulamalar'a taşı" },
        ["place.text"] = new[] { "The Hub is running from another place. From Applications it can update itself and start at login.", "Hub başka bir yerden çalışıyor. Uygulamalar klasöründeyken kendini güncelleyebilir ve oturum açınca başlayabilir." },
        ["place.step2"] = new[] { "In Finder, drag it to the Applications folder.", "Finder'da onu Uygulamalar klasörüne sürükle." },
        ["place.step3"] = new[] { "Open it from there.", "Oradan aç." },
        ["place.show"] = new[] { "Show in Finder and quit", "Finder'da göster ve çık" },

        ["done.installedAllow"] = new[] { "Installed. Click Open to allow it.", "Kuruldu. İzin vermek için Aç'a bas." },
        ["done.updatedAllow"] = new[] { "Updated to {0}. Click Open to allow it.", "{0} kuruldu. İzin vermek için Aç'a bas." },
        ["done.closedForUpdate"] = new[] { "{0} was closed for the update. macOS asks again when you open it.", "{0} güncelleme için kapatıldı. Açtığında macOS yeniden soracak." },

        ["err.unexpected"] = new[] { "Something went wrong. Details are in the log.", "Bir şeyler ters gitti. Ayrıntılar günlükte." },
        ["err.package"] = new[] { "Unexpected package. Nothing was changed.", "Beklenmeyen paket. Hiçbir şey değişmedi." },
        ["err.system"] = new[] { "This version needs a newer macOS.", "Bu sürüm daha yeni bir macOS istiyor." },
        ["err.taken"] = new[] { "Another app with this name is in Applications. It wasn't touched.", "Uygulamalar'da bu adda başka bir uygulama var. Ona dokunulmadı." },
        ["err.folderOther"] = new[] { "Another user of this Mac installed it. Only they can change it.", "Bunu bu Mac'in başka bir kullanıcısı kurmuş. Yalnız o değiştirebilir." },
        ["err.folder"] = new[] { "Couldn't write to the Applications folder.", "Uygulamalar klasörüne yazılamadı." },
        ["err.replace"] = new[] { "Couldn't put the app in place. Nothing was changed.", "Uygulama yerine konamadı. Hiçbir şey değiştirilmedi." },
        ["err.appmanagement"] = new[] { "macOS didn't allow it. Nothing was changed.", "macOS izin vermedi. Hiçbir şey değiştirilmedi." },
        ["err.stillOpen"] = new[] { "The app is still open. Close it and try again.", "Uygulama hâlâ açık. Kapatıp yeniden dene." },
        ["err.remove"] = new[] { "Couldn't move it to the Trash.", "Çöp Sepeti'ne taşınamadı." },
        ["err.removeData"] = new[] { "The app is gone, but some of its data couldn't be moved.", "Uygulama gitti ama verilerinin bir kısmı taşınamadı." },
    };
}

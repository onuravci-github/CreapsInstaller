# Creaps Installer

**English** · [Türkçe](#türkçe)

The shared, branded installer of the Creaps apps (Scrapbook, Painter, Tidy, Alchemy, Cutline, Capture, Bridge).
Each app ships as one small `<Name>-<version>-Setup.exe` with the same dark look (Painter's dark theme), the Creaps flame and the app's own icon:
one big Install button, the flame filling up while it installs, and an Open button at the end. Uninstalling uses the same design.

![Creaps Installer](docs/screens-en.png)

![Folder picker and update window](docs/picker-update-en.png)

## Features

- **Installs for all users:** asks once for administrator approval (UAC) and installs to `C:\Program Files\Creaps\<Name>` (another folder can be chosen). The app itself always runs as the normal user, also when opened from the installer. An older per-user install (0.0.1, `%LOCALAPPDATA%\Programs\Creaps`) is replaced cleanly; settings and data stay.
- **Start menu shortcut** (AppUserModelID `Creaps.<Name>`), desktop shortcut (on by default, your choice is kept on updates), "Apps & features" entry.
- **Own folder picker** in the same design and language when you change the install location; it warns about folders it can't write to.
- **Safe updates:** closes the running app (also from the tray), replaces the files and puts the previous version back if anything fails.
- **Runtime included:** downloads the .NET 10 Desktop Runtime from Microsoft when it is missing (the download's signature is checked).
- **Updates from GitHub:** the apps check their GitHub Releases (at most once a day, nothing but the request is sent); the installer downloads the new version, checks its SHA-256 and updates in place.
- **Clean uninstall:** removes files, shortcuts and the app's registry entries; your settings and data only if you ask.
- **English and Turkish**, picked from the Windows display language.
- **Small:** the app's files are packed as one LZMA stream with a 64 MB dictionary. Alchemy (232 MB installed) becomes a 58 MB setup (Inno Setup: 73 MB) and installs in about 5 seconds.
- **No raw Windows error dialogs:** problems are shown on a clear error screen with "Try again" and "Copy details", and written to a log.

## Installing an app

Download `<Name>-<version>-Setup.exe` from the app's release page and run it.

The setup files are not code-signed, so Windows SmartScreen may say "Windows protected your PC".
Click **More info → Run anyway**.

Requirements: Windows 10 or 11, 64-bit. The installer runs on .NET Framework 4.8, which is part of Windows 10 (1903+) and 11.

To uninstall, use **Settings → Apps** (or "Add or remove programs").

## Creaps Hub

`CreapsHub.exe` installs, updates, opens and removes all Creaps apps from one window. It is one portable file: download it from this repository's
latest release and run it. No installation is needed.

![Creaps Hub](docs/hub-en.png)

- **Apps:** every app as a card, showing its installed version and the latest release. **Install all** and **Update all** download every setup,
  check each one's SHA-256, then install them all after a single administrator prompt.
- **App page:** click a card. It shows the poster, the app's screenshots (click one to enlarge it; ←/→ to browse, Esc to close),
  its features and the release notes ("What's new"). The ⋯ menu has the install folder, repair and uninstall.
- **Where the data comes from:** the list of apps is `catalog.json` in this repository (the Hub has a copy built in for when it is offline).
  Versions and release notes come from each app's GitHub releases, and screenshots from each app's `docs/` folder (cached).
  The Hub reads what is installed from the apps' uninstall entries.
- **Updates itself:** when this repository has a newer release with `CreapsHub.exe`, the title bar offers it.
- The Hub sends nothing but its requests to GitHub. Its log and cache are in `%LOCALAPPDATA%\Creaps\Hub`.

## For app developers

`creaps-pack` turns an app's publish folder and a `manifest.json` into the setup:

```
creaps-pack Installer\manifest.json --out Dist
```

It also writes `<Setup.exe>.sha256` for the GitHub release.
See **[docs/INTEGRATION.md](docs/INTEGRATION.md)** for the manifest fields, the new `Package.cmd`, per-app notes and
how an app uses updates (`shared/UpdateCheck.cs`, a C# 5 file the apps copy).

### Command line of a Setup.exe

| Switch | Meaning |
|---|---|
| `/silent` | No window. Exit code 0 = done, 1 = failed, 2 = cancelled. |
| `/dir=<folder>` | Install folder. |
| `/desktop`, `/nodesktop` | Desktop shortcut on/off (default: on for a new install, the earlier choice on an update). |
| `/lang=en` or `/lang=tr` | Language. |
| `/sandbox=<folder>` | Tests: install folder, shortcuts, data folders and registry are redirected under the folder and `HKCU\Software\Creaps\InstallerTest`. Nothing real is touched. |
| `--uninstall` | Uninstall (`CreapsSetup.exe` in the app folder). With `/silent`, add `/deletedata` to delete the user's data too. |
| `--update --repo <owner/repo> --version <v> [--relaunch]` | Used by the app: download that GitHub release, verify, update, restart the app. |

Log file: `%TEMP%\Creaps\<Name>-setup.log`.

## Building from source

Needs the .NET SDK (8 or newer); the .NET Framework 4.8 reference assemblies come from NuGet.

- `Build.cmd`: builds `CreapsSetup.exe` (the installer program) and `creaps-pack.exe` into `App\`. Output: `build.log`.
- `Build.cmd test`: a test build into `Tests\bin\` (not in git) whose setups accept `CREAPS_GITHUB_API`, for update tests against a local fake GitHub. Never publish setups made with it.
- `Package.cmd`: release build into `Dist\creaps-pack.exe`. Drop a `manifest.json` on it to build that app's setup right away.

Layout:

```
src\Setup     the installer (WPF, .NET Framework 4.8): window, install/upgrade/rollback, uninstall, runtime download
src\Pack      creaps-pack: packs the payload, sets the setup's icon and version info
src\Shared    manifest and payload format, used by both
src\Lzma      LZMA SDK by Igor Pavlov (public domain), unchanged
shared        UpdateCheck.cs: the update check every app copies
docs          integration guide and screenshots
```

A packed setup is the installer program, then a small zip with the manifest, icon and file list, then all of the app's files
as one solid LZMA stream, and a 32-byte trailer that points to it. Packing a big app takes a couple of minutes and about 1 GB of RAM.
The app folder keeps a copy of the same program with only the manifest and the file list attached (`CreapsSetup.exe`, about 250 KB):
it uninstalls the app and applies updates.

## Third-party code

- **LZMA SDK** by Igor Pavlov (`src/Lzma`, from https://www.7-zip.org/sdk.html): placed in the public domain.

## License

© 2026 Onur AVCI. All rights reserved. See [LICENSE](LICENSE).

---

## Türkçe

Creaps uygulamalarının (Scrapbook, Painter, Tidy, Alchemy, Cutline, Capture, Bridge) ortak, markalı kurulum programı.
Her uygulama tek ve küçük bir `<Ad>-<sürüm>-Setup.exe` dosyasıyla gelir: Painter'ın koyu temasıyla aynı görünüm, Creaps alevi ve uygulamanın kendi ikonu.
Tek bir büyük Kur düğmesi var, kurulurken alev dolar, sonunda uygulamayı açan bir düğme çıkar. Kaldırma da aynı tasarımda.

![Creaps Installer](docs/screens-tr.png)

![Klasör seçici ve güncelleme penceresi](docs/picker-update-tr.png)

### Özellikler

- **Tüm kullanıcılar için kurar:** bir kez yönetici onayı (UAC) ister ve `C:\Program Files\Creaps\<Ad>` klasörüne kurar (başka klasör de seçilebilir). Uygulamanın kendisi, kurulumdan açılsa bile, her zaman normal kullanıcı olarak çalışır. Eski kullanıcıya özel kurulum (0.0.1, `%LOCALAPPDATA%\Programs\Creaps`) temizce kaldırılır; ayarlar ve veriler kalır.
- **Başlat menüsü kısayolu** (AppUserModelID `Creaps.<Ad>`), masaüstü kısayolu (varsayılan açık, güncellemede senin seçimin korunur) ve "Uygulamalar" listesinde kayıt.
- **Kendi klasör seçicisi:** kurulum yerini değiştirirken aynı tasarımda ve aynı dilde açılır; yazılamayan klasörlerde uyarır.
- **Güvenli güncelleme:** açık uygulamayı (tepsidekini de) kapatır, dosyaları değiştirir; bir sorun çıkarsa önceki sürümü geri koyar.
- **Gereken .NET kendiliğinden gelir:** .NET 10 Desktop Runtime yoksa Microsoft'tan indirip kurar (indirilen dosyanın imzası denetlenir).
- **GitHub'dan güncelleme:** uygulamalar GitHub sürüm sayfasına bakar (günde en çok bir kez, istekten başka hiçbir şey gönderilmez); kurulum programı yeni sürümü indirir, SHA-256 özetini denetler ve yerinde günceller.
- **Temiz kaldırma:** dosyaları, kısayolları ve uygulamanın kayıt defteri izlerini siler; ayarların ve verilerin yalnız sen istersen silinir.
- **İngilizce ve Türkçe**, Windows'un diline göre seçilir.
- **Küçük:** uygulamanın dosyaları 64 MB sözlüklü tek bir LZMA akışı olarak sıkıştırılır. Alchemy (kurulu 232 MB) 58 MB'lık bir kurulum dosyası olur (Inno Setup ile 73 MB) ve yaklaşık 5 saniyede kurulur.
- **Çirkin Windows hata pencereleri yok:** sorunlar kurulumun kendi hata ekranında "Tekrar dene" ve "Ayrıntıları kopyala" ile gösterilir, ayrıntılar kayıt dosyasına yazılır.

### Uygulama kurmak

Uygulamanın sürüm sayfasından `<Ad>-<sürüm>-Setup.exe` dosyasını indirip çalıştır.

Kurulum dosyaları imzalı değil; Windows SmartScreen "Windows bilgisayarınızı korudu" diyebilir.
**Ek bilgi → Yine de çalıştır**'a tıkla.

Gereksinim: Windows 10 veya 11, 64 bit. Kurulum programı Windows 10 (1903 ve sonrası) ve 11'de hazır gelen .NET Framework 4.8 ile çalışır.

Kaldırmak için **Ayarlar → Uygulamalar**'ı kullan.

### Creaps Hub

`CreapsHub.exe` bütün Creaps uygulamalarını tek pencereden kurar, günceller, açar ve kaldırır. Tek bir dosyadır, kurulum gerektirmez:
bu deponun son sürümünden indirip çalıştır.

![Creaps Hub](docs/hub-tr.png)

- **Uygulamalar:** her uygulama bir kart; kurulu sürüm ve en yeni sürüm görünür. **Tümünü kur** ve **Tümünü güncelle** kurulum dosyalarını indirir,
  her birinin SHA-256 değerini denetler, sonra tek bir yönetici izniyle hepsini sırayla kurar.
- **Uygulama sayfası:** karta tıkla. Poster, uygulamanın ekran görüntüleri (büyütmek için tıkla; ←/→ ile gez, Esc ile kapat), özellikler
  ve sürüm notları ("Yenilikler") görünür. ⋯ menüsünde kurulum klasörü, onarma ve kaldırma var.
- **Bilgiler nereden gelir:** uygulama listesi bu depodaki `catalog.json` (çevrimdışıyken Hub'ın içindeki kopya kullanılır).
  Sürümler ve notlar her uygulamanın GitHub sürümlerinden, ekran görüntüleri her uygulamanın `docs/` klasöründen gelir (önbelleğe alınır).
  Neyin kurulu olduğunu uygulamaların kaldırma kayıtlarından okur.
- **Kendini günceller:** bu depoda `CreapsHub.exe` içeren daha yeni bir sürüm varsa başlık çubuğunda görünür.
- Hub GitHub'a isteklerinden başka bir şey göndermez. Günlüğü ve önbelleği `%LOCALAPPDATA%\Creaps\Hub` içindedir.

### Uygulama geliştirenler için

`creaps-pack`, uygulamanın yayın klasörünü ve bir `manifest.json` dosyasını kurulum dosyasına çevirir.
GitHub sürümü için `<Setup.exe>.sha256` dosyasını da yazar.
Alanlar, yeni `Package.cmd`, uygulama bazında notlar ve güncellemelerin uygulamada nasıl kullanılacağı:
**[docs/INTEGRATION.md](docs/INTEGRATION.md)** (İngilizce).

Komut satırı seçenekleri yukarıdaki İngilizce tablodadır: `/silent`, `/dir=`, `/desktop`, `/nodesktop`, `/lang=`, `/sandbox=` (testler için;
gerçek kuruluma, kısayollara ve kayıt defterine dokunmaz), `--uninstall`, `--update`. Kayıt dosyası: `%TEMP%\Creaps\<Ad>-setup.log`.

### Kaynaktan derleme

.NET SDK (8 veya üstü) gerekir.

- `Build.cmd`: kurulum programını (`CreapsSetup.exe`) ve `creaps-pack.exe`'yi `App\` klasörüne derler. Çıktı: `build.log`.
- `Build.cmd test`: güncelleme testleri için `Tests\bin\` klasörüne (git'e girmez) test derlemesi yapar; bununla yapılan kurulumlar `CREAPS_GITHUB_API` ile yerel sahte bir GitHub'a bağlanabilir. Bunlar asla yayınlanmaz.
- `Package.cmd`: yayın derlemesini `Dist\creaps-pack.exe` olarak yapar. Üzerine bir `manifest.json` bırakırsan o uygulamanın kurulum dosyasını da hemen üretir.

### Üçüncü parti kod

- **LZMA SDK** (Igor Pavlov, `src/Lzma`): kamu malı (public domain).

### Lisans

© 2026 Onur AVCI. Tüm hakları saklıdır. Kullanmak istersen önce izin iste. Ayrıntılar: [LICENSE](LICENSE).

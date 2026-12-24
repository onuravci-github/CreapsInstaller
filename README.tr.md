# Creaps Installer

[English](README.md) · **Türkçe**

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
- **Bekleyen güncellemeler:** görev çubuğu düğmesinde ve tepsi simgesinde (Mac'te Dock'ta ve menü çubuğunda) sayısını gösteren kırmızı rozet, tepsi panelinde uygulamanın üstünde kırmızı nokta.
  Hub açılışta ve tepsideyken de üç saatte bir bakar; bağlantı yoksa on dakika sonra yeniden dener.
- **Kendini günceller:** sürümü logonun yanında yazar. Tıklayınca güncel olup olmadığını gösterir, yeniden denetler ya da yeni sürümü notlarıyla sunar.
  **Tümünü güncelle** önce uygulamaları, en son Hub'ı günceller.
- **Bir uygulamadan açılınca:** Hub o uygulamanın güncellemesini, yoksa kendininkini gösterir.
- Hub GitHub'a isteklerinden başka bir şey göndermez. Günlüğü ve önbelleği `%LOCALAPPDATA%\Creaps\Hub` içindedir.

### Mac'te Creaps Hub

Son sürümden `CreapsHub-<sürüm>-Mac-arm64.dmg` (Apple Silicon) ya da `-x64.dmg` (Intel) dosyasını indir, aç ve **Creaps Hub**'ı Uygulamalar'a sürükle.
macOS 14 veya sonrası gerekir.

- Aynı uygulamaları ve sayfaları gösterir. Sürümünde henüz Mac paketi olmayan uygulamada **Henüz Mac'te yok** yazar.
- **Kurma:** Hub `<Uygulama>-<sürüm>-Mac-<arm64|x64>.zip` dosyasını indirir, SHA-256 değerini denetler, geçici bir klasöre açar, beklenen uygulama olduğuna bakar
  ve `/Applications` klasörüne (yönetici olmayan kullanıcıda `~/Applications`) taşır. Açık uygulamadan önce kapanması istenir, zorla kapatılmaz;
  yeni sürüm yerine konana kadar eskisi durur.
- **Apple Silicon mı, Intel mi:** Hub Mac'in kendisine bakar ve doğru paketi seçer; kendi güncellemesinde de öyle. Apple Silicon'da bulduğu Intel sürümünü
  bir sonraki güncellemede değiştirir. Bir sürümde yalnız öbür tür varsa bunu yazar, kurmaz.
- **Kaldırma** uygulamayı Çöp Sepeti'ne taşır; ayarları ve kayıtlı verileri yalnız sen istersen.
- **İlk açılış:** Creaps uygulamalarının henüz ücretli Apple sertifikası yok. Bu yüzden macOS, Hub'ı ve uygulamaların her yeni sürümünü ilk açılışta durdurur.
  Uyarıda **Bitti**'yi seç, sonra **Sistem Ayarları → Gizlilik ve Güvenlik → Yine de Aç**. Hub indirdiklerini tarayıcılar gibi işaretler;
  böylece bu denetim kurduğu uygulamaları da kapsar. Gerektiğinde bu adımları kendisi gösterir.
- **Menü çubuğu:** ayarlardaki "Kapatınca menü çubuğunda kalsın" kurulu uygulamaların olduğu küçük bir panel verir; "Oturum açınca başlat" da oradadır.
- Ayarlar ve günlük: `~/Library/Application Support/Creaps/Hub`, önbellek: `~/Library/Caches/Creaps.Hub`. Hub'ı kaldırmak için "Oturum açınca başlat"ı kapat, sonra Hub'ı Çöp Sepeti'ne sürükle.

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

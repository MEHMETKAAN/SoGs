# Sürüm Geçmişi (Changelog)

## v1.3.1 — Windows ile Başlatma Onarımı, 5 Yeni Topluluk Dili & Tepsi Menüsü Cilası (2026-12-16)

### Kritik Düzeltmeler
- **Windows ile Otomatik Başlatma Güvenilirliği (`Autostart.cs`):**
  - Uygulama taşınmışsa veya yeni sürüm `.exe` adına geçilmişse *(ör. `SoGs-v1.1.0` → `SoGs-v1.3.1`)* kayıt defterindeki eski/silinmiş dosya yolu açılışta otomatik onarılır *(yanlışlıkla `.zip` içi `%TEMP%` klasöründen açılırsa kalıcı yol bozulmaz)*.
  - Windows Görev Yöneticisi'ndeki (`StartupApproved\Run`) gizli devre dışı bırakma durumu artık gerçekçi biçimde algılanır; uygulama içinden **"Windows ile başlat"** tekrar açıldığında bu kilit doğrudan temizlenir.
  - Sistem tepsisi menüsü ve Ayarlar penceresi başlangıç anahtarını her zaman gerçek kayıt defteri + dosya varlığı durumuna göre senkronlar.
- **Erken Açılış Tepsi Koruması & Hata İzolasyonu (`TrayController.cs`, `Program.cs`, `App.xaml.cs`):**
  - `TaskbarCreated` yayını dinlenir ve bilgisayar yeni açıldığında (`< 3 dk`) tepsi simgesi sessizce yeniden doğrulanarak hızlı açılışlarda simgenin kaybolması engellenir.
  - Üst düzey başlangıç hata koruması ve `sogs.log` açılış izi eklendi; geçici bir kısayol/Win32 hatası artık uygulamanın açılmasını kesmez.

### Arayüz & Topluluk Dilleri
- **5 Yeni Dil (Toplam 7 Dil):** Türkçe ve İngilizceye ek olarak **Almanca, İspanyolca, Fransızca, Portekizce ve Rusça** (`locales.json` v3 + 8 temanın tüm çevirileri `themes.json` v2) artık gömülü olarak da gelir.
- **Sistem Tepsisi Sağ Tık Menüsü Cilası:** Üst/alt boşluklar ferahlatıldı, tüm satır metinleri dikey ortalandı ve güncelleme ifadesi 7 dilde **"Güncelle ve yeniden başlat"** şeklinde düzeltildi.

## v1.3.0 — Tam Ekran Oyun Koruması, Dinamik Dil/Tema Kataloğu & Sessiz Güncelleme Hazırlığı (2026-12-14)

### Tam Ekran & Oyun Sıfır Rahatsızlık İyileştirmeleri
- **Tam Ekran Oyunlarda Alt+Tab Yapmadan Düşük Pil Sesi:** Bir cihazın şarjı eşiğin altına düştüğünde tam ekran oyun veya video açıkken görsel pencere ya da Windows balonu açılmaz (oyun asla aşağı atılmaz), ancak belirgin çift vuruşlu düşük pil sesi kulaklıktan çalınır.
- **Yeni Çift Vuruşlu Düşük Pil Sesi, Ses Düzeyi & Önizleme Şeridi:** `Sounds.cs` önbelleğe alınan `SoundPlayer` mimarisiyle yenilendi; düşük pil uyarısı oyun sesleri arasında hemen seçilebilen sıcak üçgen dalga çift vuruşlu melodiye geçti. **Ayarlar > Bildirimler** altına `%10–%100` ses düzeyi kaydırıcısı ve 4 sesin tamamını dinleyebileceğin kompakt şerit eklendi.
- **Çoklu Monitör Panel Yerleşimi, Tepsi Kısayolları & Çökme Koruması:** Ana panel artık her zaman imlecin bulunduğu monitörün sağ altında açılır. Sistem tepsisi sağ tık menüsüne **Sessiz mod (Rahatsız etme)** ve dinamik **Güncelle / Yeniden başlat ve güncelle** satırı, tepsi simgesine ise **orta tıkla anında yenileme** eklendi. Küresel hata yakalayıcılar (`sogs.log`) ile uygulama kararlılığı güçlendirildi.
- **GitHub Build Provenance Attestation (SLSA):** Release iş akışına GitHub'ın resmi kriptografik derleme kanıtı (`actions/attest-build-provenance`) eklendi.
- **Kısayol (`Ctrl + Alt + B`) Artık Tam Ekran Oyunu Aşağı Atmaz:** Özel tam ekran DirectX/Vulkan oyunlarında (`QUNS_RUNNING_D3D_FULL_SCREEN`) kısayol güvenle yoksayılır; çerçevesiz tam ekran (Borderless) oyunlarda ise panel odak çalmadan (`WS_EX_NOACTIVATE` + `MA_NOACTIVATE`) kısa süreliğine üstte açılıp kendiliğinden kapanır.
- **Gereksiz Windows Balon Sesinin Kaldırılması & Odak Koruması:** Windows bildirim balonları Win32 `NIIF_NOSOUND` ile sessize alınarak SoG's sesleriyle üst üste binmesi tamamen engellendi. Kalıcı kenar widget'ı kapalıyken bile bildirim yeri *"Widget'ta"* seçiliyse koyu temalı geçici kenar bildirimi odak çalmadan akıp kapanır; tam ekrana geçilirse aktif bildirim anında gizlenir.
- **Anlık Tak/Çıkar Algılama & Gecikmesiz Bildirimler:** Yeni `DeviceWatcher` (`RegisterDeviceNotification` HID + USB + PnP `WS_POPUP`), iki aşamalı bağlantı oturma taraması (`0.65 sn` + `2.2 sn`), 3 saniyelik `NoData` otomatik doğrulaması ve 15 saniyelik radyosuz Bluetooth PnP güncellemesi ile gecikmiş bildirimler giderildi.
- **Sadeleştirilmiş Güncellemeler Kartı & 4 Ses Önizlemesi:** **Güncellemeleri şimdi denetle** düğmesi **Ayarlar > Genel** içine taşındı; **Uyarı sesleri** altına 4 sesin tamamını dinleyebileceğin kompakt şerit eklendi.

### Sessiz Dinamik Kataloglar & Arka Plan Güncelleme Hazırlığı
- **Veri Tabanlı `locales.json` ve `themes.json`:** Tıpkı `devices.json` gibi çeviriler, topluluk dilleri ve renk temaları artık GitHub'dan arka planda sessizce güncellenir; yeni `.exe` indirmeye gerek kalmaz. Uygulama içi gömülü yedekler sayesinde tamamen çevrimdışı da çalışır.
- **İsteğe Bağlı Arka Plan Güncelleme İndirme (*Sonraki açılışta sessizce kur*):** Mevcut `Yeni sürüm → [Güncelle]` şeridinin yanına Ayarlar'a isteğe bağlı *"Yeni sürümleri arka planda indir"* anahtarı eklendi. Açıkken yeni sürüm arka planda indirilip SHA-256 ile doğrulanır, oyun ya da çalışma bölünmeden bir sonraki açılışta sessizce uygulanır (veya panelden `[Şimdi uygula]` ile anında başlatılır).
- **GPL-3.0 Lisansına Geçiş:** Uygulama lisansı masaüstü açık kaynak uygulamaları için en güçlü koruma standardı olan **GNU General Public License v3.0 (GPL-3.0)** olarak güncellendi.

## v1.2.0 — Otomatik Güncelleyici, Cihaz Kataloğu, Aerox 5 & Logitech Desteği (2026-12-13)

### Kritik Hata Düzeltmeleri
- **Ayarların Açılışta Sıfırlanması Giderildi:** `SettingsWindow` başlatılırken XAML kaydırıcılarının (`Cam opaklığı` ve `Düşük pil eşiği`) kayıtlı `settings.json` ayarlarını varsayılana sıfırlaması düzeltildi.
- **Arka Plan Bulanıklığı & İlk Açılış Okunabilirliği:** Ayarlar penceresinde `BlurUnderlay` Composition hedefinin çizilmemesi düzeltildi; varsayılan cam opaklığı `%32 → %62` yapılarak parlak duvar kâğıtlarında dahi okunaklı koyu cam sağlandı. Windows'ta *"Saydamlık efektleri"* kapalıysa net uyarı ve tek tıkla Windows renk ayarları bağlantısı eklendi.

### Donanım, Otomasyon & Güncellemeler
- **Veri Tabanlı `devices.json` Kataloğu & Sessiz Uzak Senkronizasyon:** **SteelSeries Aerox 5 Wireless (`1038:1852` / `1854`)** ile birlikte tüm SteelSeries kablosuz ailesi (*Aerox 3/5/9, Prime, Rival 3/650, Arctis 1/7/7+/Pro/Nova 3/5/7/Pro/GameBuds*) ve **Logitech HID++ 2.0** dinamik alıcı/kulaklık desteği eklendi. GitHub'daki `devices.json` güncellendiğinde yeni `.exe` indirmeye gerek kalmadan yeni modeller sessizce senkronize olur.
- **GitHub Otomatik Güncelleyici (0 NuGet, SHA-256 Doğrulamalı):** Yalnızca `github.com/MEHMETKAAN/SoGs` üzerinden yeni sürüm kontrolü, panel/Ayarlar güncelleme şeridi ve tek tıkla kriptografik SHA-256 doğrulamalı güncelleme eklendi *(Ayarlar'dan kapatılabilir)*.
- **Düşük RAM `Portable.zip` Paketleme & GitHub Actions CI/CD:** Tek-dosya içi sıkıştırma yerine sıkıştırmasız `Portable.zip` ile hem ~64 MB indirme boyutu hem daha düşük RAM kullanımı sağlandı. Otomatik CI testi, otomatik Release derleme ve otomatik `[Cihaz]` Issue → PR cihaz botu eklendi.

### Arayüz & Sihirbaz İyileştirmeleri
- **Canlı Bluetooth `anlık` Etiketi & Telefon Simgesi:** Yalnızca Windows Bluetooth PnP üzerinden canlı okunan bağlı cihazlarda `anlık` etiketi ve telefonlar için özel telefon simgesi eklendi.
- **`⚡ Şarj oluyor` İkonu:** Şarj olurken `< %100` durumunda şimşek simgeli `⚡ Şarj oluyor`, `%100`'de `Tam şarj` görünümü.
- **Diğer Bağlı Cihazlar Bölümü:** Pil verisi göndermeyen bağlı Bluetooth cihazları ve henüz desteklenmeyen kablosuz USB alıcıları için panelin altında varsayılanda kapalı duran `Diğer bağlı cihazlar (N)` açılır bölümü eklendi.
- **Geliştirilmiş Cihaz Bildir Sihirbazı:** GitHub ana yöntem olarak öne çıkarıldı, *"Benzer açık talepleri gör"* bağlantısı ve ikincil e-posta gönderim seçeneği eklendi.

## v1.1.0 — Animasyonlar, Rehberli Kurulum ve Cihaz Bildir Sihirbazı (2026-12-11)

### Arayüz, Animasyonlar & Görsel İyileştirmeler
- **Pil Çubuğu Gradyanı & Şarj Animasyonu:** SoG's'un tok çubuk kalınlığı korunarak soldan parlak beyaza açılıp tema rengine (veya düşük pil kırmızısına) geçen yeni gradyan ve şarj olurken çubuk boyunca akan ışık dalgası (shimmer) animasyonu eklendi.
- **Panel Başlığı Düşük Pil Özeti:** Şarjı eşiğin altına düşen aktif cihazlar için panel başlığının hemen altında kırmızı özet satırı eklendi.
- **Akıcı Açılış & Kapanış Animasyonları:** Ana panel artık hem açılırken hem kapanırken sağ alt köşeden yumuşak kayma/solma animasyonuyla hareket eder; kart girişleri, kart genişletme, ayar sekme geçişleri ve kenar widget'ı da animasyonlu hale getirildi.
- **Piksel Logo Tema Uyumluluğu & Bağlı/Boş Tepsi Simgesi:** Orijinal piksel rozet dosyası değiştirilmeden tema renklerine (tepsi simgesi dahil) dinamik uyum sağlar. Hiç cihaz bağlı değilken tepsi simgesi içi boş/soluk görünür, cihaz bağlandığında dolu ve parlayan gradyanla aydınlanır.
- **Rafine Cihaz Simgeleri:** Fare, kulaklık, gamepad ve klavye vektör simgeleri daha temiz oranlarla yenilendi.

### Yeni Özellikler & Ayarlar
- **Etkileşimli İlk Açılış Rehberi:** Kare karşılama penceresi, canlı cihaz kontrolü ve örnek panel/widget üzerinde yanıp sönen vurgu çerçeveli adım adım tur (`Hakkında → Tanıtımı yeniden göster` ile istenildiği zaman tekrar açılabilir).
- **4 Adımlı "Cihaz Bildir" Sihirbazı:** İsteğe bağlı model/% girişi, 30 saniyelik yalnızca okuyan pasif HID dinleme ve geri sayım, kişisel verilerden (seri no, MAC, bilgisayar/kullanıcı adı, telefon/hoparlör) otomatik arındırılmış rapor, `Dosyayı Not Defteri'nde aç` ve tarayıcıda GitHub / yerel klasör yönlendirmesi.
- **İlk USB HID Sorgulama İzni:** Aktif USB HID sorgusu gerektiren markalar için ilk kez tek seferlik `[İzin ver]` onay kartı eklendi.
- **Temiz Kapalı Cihaz Görünümü & Bekleme Kartları (Issue #1):** Kapalı veya bağlı olmayan cihazlarda eski son pil yüzdesi ve gri pil çubuğu artık gösterilmez; yalnızca temiz *"Kapalı"* durum etiketi görünür. USB alıcısı takılı ancak kulaklık/fare kapalı olduğunda ilk açılışta boş ekran yerine *"Kapalı veya beklemede"* kartı gösterilir; **DualSense Edge (`054C:0DF2`)** ve sabit VID/PID gerektirmeyen **Standart USB-IF HID Pil (`0x0006`/`0x0085`)** sağlayıcısı eklendi.
- **Bildirimler & Canlı Önizleme:** Bağlantı kesilme bildirimi ve sesi, ayrı `Düşük pilde uyar` anahtarı ve `Widget'ta` / `Windows` seçildiğinde anında canlı örnek bildirim önizlemesi eklendi.
- **Kenar Widget'ı Tutamak Rengi:** `Görünürlük (Her zaman / Otomatik gizle)` seçimi ve otomatik gizleme tutamacı için hazır renkler + özel renk paleti eklendi.
- **Ayarlar Düzeni & Gelişmiş Menü:** Sol menüde `Genel` üstte / `Görünüm` altta olacak şekilde güncellendi; `Veri klasörünü aç`, `Hakkında ve lisanslar` alt görünümü ve alt çubuk sürüm bilgisi eklendi.

## v1.0.0 — İlk Kararlı Sürüm (2026-12-10)

### Donanım & Pil Motoru
- **SteelSeries:** Arctis Nova 3 Wireless (2.4 GHz Dongle & Kablo) ve Aerox 3 Wireless (2.4 GHz Dongle, Kablo & Bluetooth LE) desteği; SteelSeries GG RGB trafiğiyle çakışmalara karşı otomatik yeniden deneme ve anlık kesinti koruması.
- **Sony DualSense (PS5):** USB kablolu ve Bluetooth pil okuma (Steam kapalıyken dahi çalışır) ve çoklu DualSense kol desteği.
- **Genel Destek:** Windows Bluetooth PnP pil cihazları (Classic & BLE) ve Xbox XInput oyun kumandaları.
- **Tek Kart Birleştirme:** Kablo ↔ Dongle ↔ Bluetooth geçişlerinde aynı cihazı tek kartta birleştirme.
- **Güvenli HID Geçidi:** Sistem fare/klavye koleksiyonlarını asla açmaz; sıfır NuGet paketi, sıfır ağ/internet bağlantısı.

### Arayüz & Kişiselleştirme
- Sağ alt köşede açılan Windows 11 Fluent cam efektli açılır panel, ekran ortasında yuvarlatılmış Ayarlar penceresi ve isteğe bağlı tam ekranda gizlenen kenar widget'ı.
- 8 hazır renk teması (*Olimpos Altını* varsayılan), *Windows Rengi* ve ayrı saklanan dairesel **Özel Renk** paleti.
- 3 seçilebilir logo (*Olimpos Vektör*, *Orijinal Piksel Rozeti*, *Keskin Minimal*).
- Akakçe tarzı etkileşimli 24 saatlik pil geçmişi grafiği ve bağlantı moduna duyarlı tahmini kalan süre.
- Koyu temalı sistem tepsisi sağ tık menüsü, çok satırlı tepsi ipucu ve cihaz kartı sağ tık menüsü.
- Özelleştirilebilir genel klavye kısayolu (varsayılan `Ctrl + Alt + B`).
- Gizli cihazların arka planda tamamen dondurulması, Türkçe / İngilizce dil desteği ve çevrimdışı donanım kimliği kopyalama.

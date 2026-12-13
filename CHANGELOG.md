# Sürüm Geçmişi (Changelog)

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

# Sürüm Geçmişi (Changelog)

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

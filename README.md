# ⚡ SoG's

Windows 10/11 için sıfırdan **C# (.NET 8 WPF)** ile geliştirilmiş, **tamamen çevrimdışı** ve **sıfır 3. parti bağımlılıklı** kablosuz çevre birimi pil takip uygulaması.

---

## İndirme (Hazır Sürümler)

En güncel sürümü sağ taraftaki **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)** sayfasından indirebilirsin:

- **`SoGs-v1.0.0-Portable.exe`** *(Çoğu kişi için önerilen)* — Tek dosya, kurulum veya ekstra .NET yüklemesi gerektirmez. İndirip doğrudan açabilirsin.
- **`SoGs-v1.0.0-Lightweight.exe`** *(Hafif sürüm)* — Bilgisayarında [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) zaten kuruluysa aynı uygulamanın çok daha küçük boyutlu hali.

> Not: Uygulama hiçbir zaman internete bağlanmaz, veri toplamaz ve otomatik güncelleme yapmaz.

---

## Özellikler

- **Sistem tepsisi + açılır panel:** Görev çubuğunda kalabalık yapmaz; sistem tepsisindeki simgeye sol tıklayarak ya da **`Ctrl + Alt + B`** kısayoluyla *(Ayarlar'dan değiştirilebilir)* sağ altta Windows 11 cam efektli açılır panel açılır.
- **Tek kartta akıllı birleştirme:** Aynı cihazı kablo, 2.4 GHz dongle veya Bluetooth arasında geçirdiğinde çift kart oluşturmaz; tek kartta birleştirir ve özel adını/ayarlarını korur.
- **Steam kapalıyken DualSense Bluetooth pil okuma:** Salt okunur HID sorgusuyla Steam açık olmasa bile PS5 DualSense pil yüzdesini okur; birden fazla DualSense ayrı kart olarak görünür.
- **24 saatlik etkileşimli pil geçmişi & tahmini kalan süre:** Cihaz kartına tıklayıp pil grafiğinin üzerine fareyle geldiğinde saat ve yüzde değişimlerini görebilirsin.
- **Tam kişiselleştirme:** 9 hazır renk teması (*Olimpos Altını*, *Olimpos Moru*, *Buz Mavisi*, *Zümrüt*, *Windows Rengi* vb.) + dairesel **Özel Renk** paleti, 3 logo seçeneği, cam/bulanıklık/opaklık ayarları, dinamik tepsi simgesi, isteğe bağlı kenar widget'ı ve Türkçe/İngilizce dil desteği.
- **Gizli cihazları dondurma:** İstemediğin Bluetooth cihazlarını gizlediğinde arka planda sorgulanmaz ve tamamen donuk kalır.
- **Çevrimdışı yeni cihaz kimliği kopyalama:** `Ayarlar → Genel` altından bağlı cihazların donanım kimlik özetini tek tıkla kopyalayıp yeni cihaz desteği eklenmesini sağlayabilirsin.

---

## Desteklenen Cihazlar

- **SteelSeries Aerox 3 Wireless** (2.4 GHz Dongle, USB Kablo, Bluetooth LE)
- **SteelSeries Arctis Nova 3 Wireless** (2.4 GHz Dongle, USB Kablo)
- **Sony DualSense (PS5)** (Bluetooth & USB Kablo, çoklu kol desteği)
- **Genel Bluetooth Pil Cihazları** (Windows PnP üzerinden pil bildiren kulaklık, fare, klavye, hoparlör vb.)
- **Xbox Oyun Kumandaları** (XInput & Bluetooth)

---

## Kaynaktan Derleme

Gereksinim: **.NET 8 SDK (Windows x64)**

```powershell
dotnet build SoGs.sln
dotnet run --project tests\SoGs.Tests
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's — Windows Peripheral Battery Monitor" width="100%">
</p>

<h1 align="center">⚡ SoG's</h1>

<p align="center">
  <strong>Windows 10/11 için %100 çevrimdışı, sıfır 3. parti bağımlılıklı kablosuz cihaz pil takip uygulaması.</strong>
</p>

<p align="center">
  <a href="README.md"><strong>Türkçe</strong></a> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/badge/Sürüm-v1.0.0-F5BE41?style=for-the-badge&labelColor=161311" alt="v1.0.0"></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=for-the-badge&labelColor=161311" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/.NET%208-WPF-7C3AED?style=for-the-badge&labelColor=161311" alt=".NET 8 WPF">
  <img src="https://img.shields.io/badge/Ağ%20Erişimi-%25100%20Çevrimdışı-34D399?style=for-the-badge&labelColor=161311" alt="100% Offline">
  <img src="https://img.shields.io/badge/Bağımlılık-0%20NuGet-FB923C?style=for-the-badge&labelColor=161311" alt="Zero Dependencies">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lisans-MIT-94A3B8?style=for-the-badge&labelColor=161311" alt="MIT License"></a>
</p>

---

## ⬇️ İndir

En güncel sürüme **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)** sayfasından veya doğrudan aşağıdaki linklerden ulaşabilirsin:

| Sürüm | Boyut | Gereksinim | Kimler İçin? | İndir |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Önerilen)* | ~163 MB | Kurulum gerekmez | Çoğu kullanıcı — indirip doğrudan aç | [**İndir (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.0.0/SoGs-v1.0.0-Portable.exe) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | .NET 8 zaten kurulu olanlar için hafif paket | [**İndir (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.0.0/SoGs-v1.0.0-Lightweight.exe) |

<details>
<summary><strong>Windows SmartScreen uyarısı çıkarsa ne yapmalıyım?</strong></summary>

SoG's bireysel açık kaynak bir proje olduğu için ücretli dijital imza sertifikasıyla imzalanmamıştır. İlk açılışta Windows *"Windows kişisel bilgisayarınızı korudu"* uyarısı gösterirse **Ek bilgi → Yine de çalıştır** seçerek açabilirsin. Tüm kaynak kodlar bu depoda açıktır ve her sürümün SHA-256 özeti [Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest) sayfasında paylaşılır.

</details>

---

## 🖼️ Arayüz

<p align="center">
  <img src="docs/images/panel-preview.png" alt="SoG's Ana Panel Önizlemesi" width="540">
</p>

> Sistem tepsisindeki simgeye sol tıklayarak veya herhangi bir ekrandan **`Ctrl + Alt + B`** tuşlayarak paneli anında açıp kapatabilirsin.

---

## ✨ Öne Çıkan Özellikler

| Özellik | Açıklama |
| :--- | :--- |
| **Tek Kartta Akıllı Birleştirme** | Aynı cihazı Kablo ↔ 2.4 GHz Dongle ↔ Bluetooth arasında geçirdiğinde çift kart oluşturmaz; tek kartta tutar, özel adını ve eşik ayarını korur. |
| **Steam'siz DualSense Bluetooth** | Salt okunur HID sorgusuyla Steam açık olmasa bile PS5 DualSense pil yüzdesini okur. Birden fazla DualSense kolu bağlıysa her biri ayrı kart olarak görünür. |
| **Etkileşimli 24 Saat Pil Grafiği** | Cihaz kartına tıkladığında son 24 saatlik pil grafiği açılır; grafiğin üzerine fareyle gelerek saat ve yüzde değişimlerini canlı inceleyebilir, tahmini kalan süreyi görebilirsin. |
| **10 Temalı Görünüm Stüdyosu** | 8 özel hazır tema (*Olimpos Altını*, *Olimpos Moru*, *Buz Mavisi*, *Zümrüt*, *Bulut Ateşi*, *Kızıl Mercan*, *Kraliyet Mavisi*, *Klasik Kehribar*), *Windows Rengi* ve dairesel **Özel Renk** paleti. |
| **Özgün Kişiselleştirme** | 3 logo seçeneği, Cam / Sistem (Mica) / Düz pencere yüzeyi, canlı opaklık ve bulanıklık kontrolü, koyu temalı tepsi sağ tık menüsü ve dinamik tepsi simgesi (Logo / Pil Yüzdesi / Pil Halkası). |
| **Kısayol & Kenar Widget'ı** | Varsayılan **`Ctrl + Alt + B`** kısayolunu Ayarlar'dan istediğin tuş kombinasyonuyla değiştirebilir, istersen oyunlarda otomatik gizlenen yüzer kenar widget'ını açabilirsin. |
| **Donuk Gizli Cihazlar** | Listede görmek istemediğin telefon/hoparlör gibi Bluetooth cihazlarını gizlediğinde arka planda hiç sorgulanmaz, bildirim veya geçmiş kaydı üretmez. |
| **%100 Çevrimdışı & Güvenli** | Sıfır NuGet paketi, sıfır internet bağlantısı, sıfır telemetri. Yalnızca yerleşik Windows DLL'lerini (`hid.dll`, `setupapi.dll`, `user32.dll`, `dwmapi.dll`, `xinput1_4.dll`) kullanır. |

---

## 🎧 Desteklenen Cihazlar

| Cihaz | Bağlantı Türleri | Pil Hassasiyeti | Notlar |
| :--- | :--- | :---: | :--- |
| **SteelSeries Arctis Nova 3 Wireless** | 2.4 GHz Dongle, USB Kablo | **%1** | Kablolu şarj modunda tek kartta birleşir |
| **SteelSeries Aerox 3 Wireless** | 2.4 GHz Dongle, USB Kablo, Bluetooth LE | **%5** *(donanım adımı)* | SteelSeries GG açıkken dahi çakışmasız okuma |
| **Sony DualSense (PS5)** | Bluetooth, USB Kablo | **%10** *(4-bit donanım)* | Steam kapalıyken çalışır; çoklu kol destekli |
| **Genel Bluetooth Cihazları** | Classic BT & Bluetooth LE | **%1** *(cihaza bağlı)* | Windows PnP pil servisi bildiren tüm cihazlar |
| **Xbox Oyun Kumandaları** | Xbox Alıcı, Bluetooth, Kablo | **4 kademe / %1** | XInput + Bluetooth akıllı tekilleştirme |

### ➕ Yeni Cihaz Desteği İsteme

Özel 2.4 GHz USB dongle kullanan bir cihazın henüz görünmüyorsa:
1. Uygulamada **Ayarlar → Genel → Bağlı cihaz kimliklerini kopyala** butonuna bas *(hiçbir veri internete gönderilmez; kullanıcı adı veya ham MAC adresi içermez)*.
2. **[Yeni Cihaz Desteği İsteği](https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml)** açıp kopyalanan özeti yapıştır.

---

## ❓ Sık Sorulan Sorular

<details>
<summary><strong>Aerox 3 neden %5'er, DualSense neden %10'ar düşüyor?</strong></summary>

SoG's hiçbir zaman yapay/uydurma ara yüzde üretmez; doğrudan cihazın içindeki çipin bilgisayara bildirdiği gerçek veriyi gösterir. Arctis Nova 3 gibi `%1` raporlayan cihazlarda `59% → 58%`, Aerox 3 Dongle'da donanımın gönderdiği `1..21` adımına göre `%5` adımlarla, DualSense'te ise Sony'nin 4-bitlik raporuna göre `%10` adımlarla güncellenir.

</details>

<details>
<summary><strong>Tahmini kalan süre ilk açılışta neden görünmüyor?</strong></summary>

Tek bir pil adımından yanıltıcı/şişik süre tahmini üretmemek için SoG's aynı bağlantı modunda en az **2 gerçek pil düşüşü (3 farklı yüzde seviyesi)** gözlemledikten sonra tahmini kalan süreyi gösterir.

</details>

<details>
<summary><strong>Ayarlar ve pil geçmişi nerede saklanıyor?</strong></summary>

Tüm yerel veriler yalnızca kendi bilgisayarında `%LOCALAPPDATA%\SoGs` klasöründe tutulur (`settings.json`, `cache.json`, `history.json`). Hiçbir veri dışarı gönderilmez.

</details>

<details>
<summary><strong>Komut satırı parametreleri nelerdir?</strong></summary>

- `SoGs.exe --demo` — Örnek cihaz verileriyle önizleme modunda açar.
- `SoGs.exe --diag` — Bağlı HID / Bluetooth cihazlarının canlı okuma dökümünü yazdırır.

</details>

---

## 🛠️ Kaynaktan Derleme

Gereksinim: **.NET 8 SDK (Windows x64)**

```powershell
# Derle
dotnet build SoGs.sln

# Tüm birim testlerini çalıştır (55 test, 0 dış bağımlılık)
dotnet run --project tests\SoGs.Tests

# Lightweight ve Portable .exe paketlerini üret
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

---

<p align="center">
  <a href="CHANGELOG.md">Sürüm Geçmişi</a> · <a href="https://github.com/MEHMETKAAN/SoGs/issues">Sorun / Cihaz Bildir</a> · <a href="LICENSE">MIT Lisansı</a>
</p>

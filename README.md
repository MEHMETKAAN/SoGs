<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's — Kablosuz Cihaz Pil Takibi" width="100%">
</p>

<h1 align="center">⚡ SoG's</h1>

<p align="center">
  <strong>Windows 10 ve 11 için tamamen çevrimdışı, hafif ve sade kablosuz cihaz pil takip uygulaması.</strong>
</p>

<p align="center">
  <a href="README.md"><strong>Türkçe</strong></a> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/badge/Sürüm-v1.1.0-F5BE41?style=for-the-badge&labelColor=161311" alt="v1.1.0"></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=for-the-badge&labelColor=161311" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/.NET%208-WPF-7C3AED?style=for-the-badge&labelColor=161311" alt=".NET 8 WPF">
  <img src="https://img.shields.io/badge/Çevrimdışı-%25100%20Yerel-34D399?style=for-the-badge&labelColor=161311" alt="100% Çevrimdışı">
  <img src="https://img.shields.io/badge/Bağımlılık-0%20NuGet-FB923C?style=for-the-badge&labelColor=161311" alt="0 NuGet">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lisans-MIT-94A3B8?style=for-the-badge&labelColor=161311" alt="MIT Lisansı"></a>
</p>

---

## ⬇️ İndir

En güncel sürümü **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)** sayfasından veya aşağıdaki bağlantılardan indirebilirsin:

| Sürüm | Boyut | Gereksinim | Kimler İçin? | İndir |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Önerilen)* | ~163 MB | Kurulum gerekmez | Çoğu kullanıcı — indirip doğrudan çalıştır | [**İndir (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.1.0/SoGs-v1.1.0-Portable.exe) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | .NET 8 zaten kuruluysa hafif sürüm | [**İndir (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.1.0/SoGs-v1.1.0-Lightweight.exe) |

<details>
<summary><strong>Windows SmartScreen uyarısı çıkarsa ne yapmalıyım?</strong></summary>

SoG's bireysel bir açık kaynak proje olduğu için ücretli kod imza sertifikasıyla imzalanmamıştır. İlk açılışta Windows *"Windows kişisel bilgisayarınızı korudu"* uyarısı gösterirse **Ek bilgi → Yine de çalıştır** seçerek açabilirsin. Tüm kaynak kodlar bu depoda açıktır ve her sürümün SHA-256 doğrulama özeti [Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest) sayfasında yer alır.

</details>

---

## 🖼️ Arayüz

<p align="center">
  <img src="docs/images/panel-preview.png" alt="SoG's Ana Panel Önizlemesi" width="520">
</p>

> Sistem tepsisindeki simgeye sol tıklayarak veya herhangi bir ekrandan **`Ctrl + Alt + B`** *(Ayarlar'dan değiştirilebilir)* tuşlayarak paneli anında açıp kapatabilirsin.

---

## ✨ Özellikler

| Özellik | Açıklama |
| :--- | :--- |
| **Tek Kartta Birleştirme** | Aynı cihazı Kablo ↔ 2.4 GHz Dongle ↔ Bluetooth arasında geçirdiğinde çift kart oluşturmaz; özel adını, sabitlemeyi ve düşük pil eşiğini korur. |
| **Steam'siz DualSense Bluetooth** | Salt-okunur HID sorgusuyla Steam kapalıyken bile DualSense ve DualSense Edge pil yüzdesini okur; birden fazla kolu ayrı ayrı gösterir. |
| **24 Saatlik Pil Grafiği & Kalan Süre** | Cihaz kartına tıklayarak son 24 saatlik pil grafiğini inceleyebilir, fareyle grafiğin üzerine gelerek saat ve yüzde değişimlerini görebilirsin. |
| **Kişiselleştirilebilir Temalar** | 8 hazır tema (*Olimpos Altını*, *Olimpos Moru*, *Buz Mavisi*, *Zümrüt*, *Bulut Ateşi*, *Kızıl Mercan*, *Kraliyet Mavisi*, *Klasik Kehribar*), *Windows Rengi*, özel renk paleti, 3 logo ve Cam / Mica / Düz yüzey seçenekleri. |
| **Yüzer Kenar Widget'ı** | İsteğe bağlı açılan, tam ekran oyunlarda otomatik gizlenen, iki aşamalı açılan ve ekranın sol ya da sağ kenarına sürüklenebilen kenar widget'ı. |
| **Temiz Kapalı & Gizli Cihazlar** | Kapalı cihazlarda eski pil yüzdesi gösterilmez; gizlediğin telefon veya hoparlör gibi cihazlar arka planda hiç sorgulanmaz. |
| **İlk Açılış Rehberi & Cihaz Bildir** | İlk çalıştırmada kısa tanıtım turu; desteklenmeyen yeni cihazlar için kişisel verileri otomatik temizleyen 4 adımlı pasif dinleme sihirbazı. |
| **%100 Çevrimdışı & Bağımsız** | Sıfır NuGet paketi, sıfır internet erişimi, sıfır telemetri. Yalnızca yerleşik Windows kütüphanelerini (`hid.dll`, `setupapi.dll`, `user32.dll`, `dwmapi.dll`, `xinput1_4.dll`) kullanır. |

---

## 🎧 Desteklenen Cihazlar

| Cihaz | Bağlantı Türleri | Pil Adımı | Notlar |
| :--- | :--- | :---: | :--- |
| **SteelSeries Arctis Nova 3 Wireless** | 2.4 GHz Dongle, USB Kablo | **%1** | Kablo ve dongle tek kartta birleşir; kapalıyken bekleme kartı gösterir |
| **SteelSeries Aerox 3 Wireless** | 2.4 GHz Dongle, USB Kablo, Bluetooth LE | **%5** *(donanım adımı)* | SteelSeries GG açıkken çakışmasız okuma |
| **Sony DualSense & DualSense Edge (PS5)** | Bluetooth, USB Kablo | **%10** *(4-bit donanım)* | Steam kapalıyken çalışır; çoklu kol destekli |
| **Standart USB-IF HID Pil Cihazları** | USB / Kablosuz HID | **%1** *(cihaza bağlı)* | Sabit model listesi gerekmeden salt-okunur otomatik algılama |
| **Genel Bluetooth Cihazları** | Classic BT & Bluetooth LE | **%1** *(cihaza bağlı)* | Windows Bluetooth pil servisi bildiren tüm cihazlar |
| **Xbox Oyun Kumandaları** | Xbox Alıcı, Bluetooth, Kablo | **4 kademe / %1** | XInput ve Bluetooth akıllı tekilleştirme |

### ➕ Yeni Cihaz Desteği İsteme

Özel 2.4 GHz USB alıcısı kullanan bir cihazın henüz görünmüyorsa:
1. Uygulamada **Ayarlar → Genel → Gelişmiş → Cihaz bildir** sihirbazını aç *(30 saniye boyunca yalnızca okuyan pasif dinleme yapar; seri no, MAC adresi, bilgisayar ve kullanıcı adı otomatik kaldırılır)*.
2. **[Yeni Cihaz Desteği İsteği](https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml)** açıp hazırlanan raporu yapıştır.

---

## ❓ Sık Sorulan Sorular

<details>
<summary><strong>Aerox 3 neden %5'er, DualSense neden %10'ar düşüyor?</strong></summary>

SoG's tahmini ara yüzde uydurmaz; doğrudan cihazın çipinin bilgisayara bildirdiği gerçek veriyi gösterir. Arctis Nova 3 gibi `%1` raporlayan cihazlarda `59% → 58%`, Aerox 3 Dongle'da donanımın gönderdiği adımlara göre `%5`, DualSense'te ise Sony'nin 4-bit raporuna göre `%10` adımlarla güncellenir.

</details>

<details>
<summary><strong>Tahmini kalan süre ilk açılışta neden görünmüyor?</strong></summary>

Tek bir pil düşüşünden yanıltıcı süre hesabı çıkarmamak için SoG's aynı bağlantı modunda en az **2 gerçek düşüş (3 farklı yüzde seviyesi)** gözlemledikten sonra tahmini kalan süreyi gösterir.

</details>

<details>
<summary><strong>Ayarlar ve pil geçmişi nerede saklanıyor?</strong></summary>

Tüm veriler yalnızca kendi bilgisayarında `%LOCALAPPDATA%\SoGs` klasöründe tutulur (`settings.json`, `cache.json`, `history.json`). Hiçbir veri dışarı gönderilmez.

</details>

<details>
<summary><strong>Komut satırı parametreleri nelerdir?</strong></summary>

- `SoGs.exe --demo` — Örnek cihaz verileriyle önizleme modunda açar.
- `SoGs.exe --diag` — Bağlı HID ve Bluetooth cihazlarının canlı okuma dökümünü yazdırır.

</details>

---

## 🛠️ Kaynaktan Derleme

Gereksinim: **.NET 8 SDK (Windows x64)**

```powershell
# Derle
dotnet build SoGs.sln

# Tüm birim testlerini çalıştır (64 test, 0 dış bağımlılık)
dotnet run --project tests\SoGs.Tests

# Lightweight ve Portable .exe paketlerini üret
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

---

<p align="center">
  <a href="CHANGELOG.md">Sürüm Geçmişi</a> · <a href="https://github.com/MEHMETKAAN/SoGs/issues">Sorun / Cihaz Bildir</a> · <a href="LICENSE">MIT Lisansı</a>
</p>

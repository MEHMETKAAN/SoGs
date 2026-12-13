<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's — Kablosuz Cihaz Pil Takibi" width="100%">
</p>

<h1 align="center">⚡ SoG's</h1>

<p align="center">
  <strong>Windows 10 ve 11 için hafif, açık kaynaklı ve sıfır üçüncü parti bağımlılıklı kablosuz cihaz pil takip uygulaması.</strong>
</p>

<p align="center">
  <a href="README.md"><strong>Türkçe</strong></a> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/badge/Sürüm-v1.2.0-F5BE41?style=for-the-badge&labelColor=161311" alt="v1.2.0"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/MEHMETKAAN/SoGs/ci.yml?branch=main&style=for-the-badge&label=CI&labelColor=161311" alt="CI Durumu"></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=for-the-badge&labelColor=161311" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/.NET%208-WPF-7C3AED?style=for-the-badge&labelColor=161311" alt=".NET 8 WPF">
  <img src="https://img.shields.io/badge/Bağımlılık-0%20NuGet-FB923C?style=for-the-badge&labelColor=161311" alt="0 NuGet">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lisans-MIT-94A3B8?style=for-the-badge&labelColor=161311" alt="MIT Lisansı"></a>
</p>

---

## ⬇️ İndir

En güncel sürümü **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)** sayfasından veya aşağıdaki bağlantılardan indirebilirsin:

| Sürüm | Boyut | Gereksinim | Kimler İçin? | İndir |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Önerilen)* | ~64 MB | Kurulum gerekmez | Çoğu kullanıcı — arşivi aç ve düşük RAM'li `SoGs.exe`'yi doğrudan çalıştır | [**İndir (.zip)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.2.0/SoGs-v1.2.0-Portable.zip) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | .NET 8 zaten kuruluysa en küçük tek dosya sürümü | [**İndir (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.2.0/SoGs-v1.2.0-Lightweight.exe) |

<details>
<summary><strong>Windows SmartScreen uyarısı çıkarsa ne yapmalıyım?</strong></summary>

SoG's bireysel bir açık kaynak proje olduğu için ücretli kod imza sertifikasıyla imzalanmamıştır. İlk açılışta Windows *"Windows kişisel bilgisayarınızı korudu"* uyarısı gösterirse **Ek bilgi → Yine de çalıştır** seçerek açabilirsin. Tüm kaynak kodlar bu depoda açıktır, derlemeler GitHub Actions üzerinde tekrarlanabilir şekilde üretilir ve her sürümün `SHA256SUMS` doğrulama özeti [Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest) sayfasında yer alır.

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
| **Geniş SteelSeries & Logitech Desteği** | Veri tabanlı `devices.json` kataloğu sayesinde **Aerox 3/5/9, Arctis Nova 3/5/7/Pro, GameBuds, Rival/Prime** ve **Logitech Bolt / Unifying / Lightspeed** (HID++ 2.0) cihazlarını otomatik okur. |
| **Sessiz Cihaz Kataloğu & SHA-256 Güncelleyici** | Yeni modeller eklendiğinde `.exe` indirmeden GitHub'daki `devices.json` sessizce senkronize olur. Uygulama güncellemeleri yalnızca `github.com/MEHMETKAAN/SoGs` üzerinden `SHA256SUMS` doğrulamasıyla tek tıkla kurulur *(Ayarlar'dan tek anahtarla tamamen çevrimdışı moda alınabilir)*. |
| **Steam'siz DualSense Bluetooth** | Salt-okunur HID sorgusuyla Steam kapalıyken bile DualSense ve DualSense Edge pil yüzdesini okur; birden fazla kolu ayrı ayrı gösterir. |
| **Canlı Bluetooth `anlık` & Diğer Cihazlar** | Windows Bluetooth'tan canlı okunan cihazlarda `anlık` etiketi, telefonlar için özel telefon simgesi, `< %100` şarjda `⚡ Şarj oluyor` ve pil verisi göndermeyen bağlı cihazlar için kapalı duran `Diğer bağlı cihazlar` çekmecesi. |
| **24 Saatlik Pil Grafiği & Kalan Süre** | Cihaz kartına tıklayarak son 24 saatlik pil grafiğini inceleyebilir, fareyle grafiğin üzerine gelerek saat ve yüzde değişimlerini görebilirsin. |
| **Kişiselleştirilebilir Temalar & Cam Yüzey** | 8 hazır tema (*Olimpos Altını* varsayılan), *Windows Rengi*, özel renk paleti, 3 logo ve Cam / Mica / Düz yüzey seçenekleri. |
| **Yüzer Kenar Widget'ı** | İsteğe bağlı açılan, tam ekran oyunlarda otomatik gizlenen, iki aşamalı açılan ve ekranın sol ya da sağ kenarına sürüklenebilen kenar widget'ı. |
| **Sıfır Telemetri & 0 NuGet Bağımlılığı** | Sıfır üçüncü parti paket, sıfır reklam/telemetri. Yalnızca yerleşik Windows kütüphanelerini (`hid.dll`, `setupapi.dll`, `user32.dll`, `dwmapi.dll`, `xinput1_4.dll`) kullanır. |

---

## 🎧 Desteklenen Cihazlar

| Marka / Aile | Desteklenen Modeller & Bağlantı Türleri | Notlar |
| :--- | :--- | :--- |
| **SteelSeries Kablosuz Ailesi** | **Arctis Nova 3 / 5 / 7 / Pro, GameBuds, Arctis 1 / 7 / 7+**, **Aerox 3 / 5 / 9 Wireless**, **Prime**, **Rival 3 / 650** *(2.4 GHz Dongle, USB Kablo, BLE)* | Tek kart birleştirme; GG açıkken çakışmasız okuma; kapalıyken bekleme kartı |
| **Logitech Kablosuz (HID++ 2.0)** | **Bolt, Unifying, Lightspeed & Nano** alıcılar (*MX Master, G Pro X Superlight, MX Keys, G915 vb.*) + **Logitech G733 / G535 / G533 / G Pro X** kablosuz kulaklıklar | Fare ve klavyeler sabit PID gerekmeden dinamik HID++ 2.0 ile otomatik tanınır |
| **Sony DualSense & DualSense Edge** | Bluetooth & USB Kablo | Steam kapalıyken çalışır; çoklu kol destekli *(4-bit donanım, %10 adım)* |
| **Standart USB-IF HID Pil Cihazları** | USB / Kablosuz HID (`0x0006` / `0x0085`) | Sabit model listesi gerekmeden salt-okunur otomatik algılama |
| **Genel Bluetooth Cihazları** | Classic BT & Bluetooth LE | Windows PnP pil servisi bildiren tüm cihazlar (`anlık` etiketi + telefon simgesi) |
| **Xbox Oyun Kumandaları** | Xbox Alıcı, Bluetooth, USB Kablo | XInput ve Bluetooth akıllı tekilleştirme |

### ➕ Yeni Cihaz Desteği İsteme

Özel 2.4 GHz USB alıcısı kullanan bir cihazın henüz görünmüyorsa:
1. Uygulamada **Ayarlar → Genel → Gelişmiş → Cihaz bildir** sihirbazını aç *(30 saniye boyunca yalnızca okuyan pasif dinleme yapar; seri no, MAC adresi, bilgisayar ve kullanıcı adı otomatik kaldırılır)*.
2. **GitHub** üzerinden **[Yeni Cihaz Desteği İsteği](https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml)** açıp raporu yapıştır. Otomatik cihaz botu bilinen protokolleri tespit edip `devices.json` için hazır PR açar; onaylandığında yeni `.exe` beklemeden tüm kullanıcılara sessizce ulaşır.

---

## ❓ Sık Sorulan Sorular

<details>
<summary><strong>SoG's internete bağlanıyor mu?</strong></summary>

Sıfır telemetri ve sıfır üçüncü parti sunucu vardır. Varsayılan olarak yalnızca `github.com/MEHMETKAAN/SoGs` adresinden yeni sürüm kontrolü ve `devices.json` cihaz kataloğu eşitlemesi yapar. **Ayarlar → Genel → Güncellemeler** bölümündeki anahtarı kapattığında uygulama %100 çevrimdışı çalışır ve tek bir ağ isteği dahi göndermez.

</details>

<details>
<summary><strong>Aerox 3 / 5 neden %5'er, DualSense ve bazı Bluetooth telefonlar neden %10'ar düşüyor?</strong></summary>

SoG's tahmini ara yüzde uydurmaz; doğrudan cihazın çipinin veya Windows Bluetooth servisinin bildirdiği gerçek veriyi gösterir. Arctis Nova 3 gibi `%1` raporlayan cihazlarda `59% → 58%`, Aerox serisinde donanımın gönderdiği adımlara göre `%5`, DualSense ve Android HFP Bluetooth telefonlarda `%10` adımlarla güncellenir.

</details>

<details>
<summary><strong>Tahmini kalan süre ilk açılışta neden görünmüyor?</strong></summary>

Tek bir pil düşüşünden yanıltıcı süre hesabı çıkarmamak için SoG's aynı bağlantı modunda en az **2 gerçek düşüş (3 farklı yüzde seviyesi)** gözlemledikten sonra tahmini kalan süreyi gösterir.

</details>

<details>
<summary><strong>Ayarlar ve pil geçmişi nerede saklanıyor?</strong></summary>

Tüm kişisel veriler yalnızca kendi bilgisayarında `%LOCALAPPDATA%\SoGs` klasöründe tutulur (`settings.json`, `cache.json`, `history.json`, `devices.json`). Hiçbir kullanım verisi dışarı gönderilmez.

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

# Tüm birim testlerini çalıştır (74 test, 0 dış bağımlılık)
dotnet run --project tests\SoGs.Tests

# Portable.zip, Lightweight.exe ve SHA256SUMS paketlerini üret
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

---

<p align="center">
  <a href="CHANGELOG.md">Sürüm Geçmişi</a> · <a href="CONTRIBUTING.md">Katkıda Bulun</a> · <a href="SECURITY.md">Güvenlik</a> · <a href="THIRD-PARTY-NOTICES.md">Açık Kaynak Bildirimleri</a> · <a href="https://github.com/MEHMETKAAN/SoGs/issues">Sorun / Cihaz Bildir</a> · <a href="LICENSE">MIT Lisansı</a>
</p>

<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's — Kablosuz Cihaz Pil Takibi" width="100%">
</p>

<h1 align="center">⚡ SoG's</h1>

<p align="center">
  <strong>Windows 10 ve 11 için hafif, sıfır bağımlılıklı ve telemetrisiz kablosuz cihaz pil takip uygulaması.</strong>
</p>

<p align="center">
  <a href="README.md"><strong>Türkçe</strong></a> · <a href="README.en.md">English</a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/github/v/release/MEHMETKAAN/SoGs?style=for-the-badge&label=Sürüm&color=F5BE41&labelColor=161311" alt="Son Sürüm"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/releases"><img src="https://img.shields.io/github/downloads/MEHMETKAAN/SoGs/total?style=for-the-badge&label=İndirme&color=38BDF8&labelColor=161311" alt="Toplam İndirme"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/MEHMETKAAN/SoGs/ci.yml?branch=main&style=for-the-badge&label=CI&labelColor=161311" alt="CI Durumu"></a>
  <img src="https://img.shields.io/badge/Bağımlılık-0%20NuGet-FB923C?style=for-the-badge&labelColor=161311" alt="0 NuGet">
  <img src="https://img.shields.io/badge/Telemetri-Sıfır-34D399?style=for-the-badge&labelColor=161311" alt="Sıfır Telemetri">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lisans-MIT-94A3B8?style=for-the-badge&labelColor=161311" alt="MIT Lisansı"></a>
</p>

<p align="center">
  <a href="#indir">İndir</a> ·
  <a href="#ozellikler">Özellikler</a> ·
  <a href="#cihazlar">Desteklenen Cihazlar</a> ·
  <a href="#gizlilik">Gizlilik &amp; Ağ</a> ·
  <a href="#cihaz-ekle">Cihaz Ekle</a> ·
  <a href="#derleme">Geliştiriciler</a>
</p>

---

<a id="indir"></a>
## ⬇️ İndir

En güncel sürümü **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)** sayfasından veya aşağıdaki doğrudan bağlantılardan indirebilirsin:

| Sürüm | Boyut | Gereksinim | Kimler İçin? | İndir |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Önerilen)* | ~64 MB | Kurulum gerekmez | Çoğu kullanıcı — arşivi aç ve düşük RAM'li `SoGs.exe`'yi doğrudan çalıştır | [**İndir (.zip)**](https://github.com/MEHMETKAAN/SoGs/releases/latest/download/SoGs-v1.2.0-Portable.zip) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | .NET 8 zaten kuruluysa en küçük tek dosya sürümü | [**İndir (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/latest/download/SoGs-v1.2.0-Lightweight.exe) |

<details>
<summary><strong>Windows SmartScreen uyarısı çıkarsa ne yapmalıyım?</strong></summary>

SoG's bireysel bir açık kaynak proje olduğu için henüz kod imza sertifikasıyla imzalanmamıştır *(SignPath Foundation açık kaynak imza başvurusu planlanmaktadır)*. İlk açılışta Windows *"Windows kişisel bilgisayarınızı korudu"* uyarısı gösterirse **Ek bilgi → Yine de çalıştır** seçerek açabilirsin. Tüm derlemeler GitHub Actions üzerinde herkese açık kaynak koddan tekrarlanabilir şekilde üretilir ve her sürümde `SHA256SUMS` doğrulama özetleri yayınlanır.

</details>

---

## 🖼️ Arayüz

<p align="center">
  <img src="docs/images/panel-preview.png" alt="SoG's Ana Panel Önizlemesi" width="520">
</p>

> Sistem tepsisindeki simgeye sol tıklayarak veya herhangi bir ekrandan **`Ctrl + Alt + B`** *(Ayarlar'dan değiştirilebilir)* tuşlayarak paneli anında açıp kapatabilirsin.

---

<a id="ozellikler"></a>
## ✨ Özellikler

| Özellik | Açıklama |
| :--- | :--- |
| **Tek Kartta Birleştirme** | Aynı cihazı Kablo ↔ 2.4 GHz Dongle ↔ Bluetooth arasında geçirdiğinde çift kart oluşturmaz; özel adını, sabitlemeyi ve düşük pil eşiğini korur. |
| **Geniş Çoklu Marka Desteği** | Veri tabanlı [`devices.json`](devices.json) kataloğu sayesinde **SteelSeries** kablosuz ailesini, dinamik **Logitech HID++ 2.0** alıcı/kulaklıklarını, **DualSense**, **Standart USB HID**, **Bluetooth** ve **Xbox** cihazlarını tek arayüzde izler. |
| **Sessiz Katalog & SHA-256 Güncelleyici** | Yeni modeller eklendiğinde `.exe` indirmeden `devices.json` arka planda sessizce güncellenir. Uygulama güncellemeleri yalnızca `github.com/MEHMETKAAN/SoGs` üzerinden kriptografik `SHA256SUMS` doğrulamasıyla tek tıkla kurulur *(isteğe bağlı — Ayarlar'dan tek anahtarla %100 çevrimdışı moda alınabilir)*. |
| **Steam'siz DualSense Bluetooth** | Salt-okunur HID sorgusuyla Steam kapalıyken bile DualSense ve DualSense Edge pil yüzdesini okur; birden fazla kolu ayrı ayrı gösterir. |
| **Canlı Gösterge & Diğer Cihazlar** | Windows Bluetooth'tan canlı okunan cihazlarda `anlık` etiketi, telefonlar için özel telefon simgesi, `< %100` şarjda `⚡ Şarj oluyor` (`%100`'de `Tam şarj`) ve pil verisi göndermeyen bağlı cihazlar için varsayılanda kapalı `Diğer bağlı cihazlar` çekmecesi. |
| **24 Saatlik Pil Grafiği & Kalan Süre** | Cihaz kartına tıklayarak son 24 saatlik etkileşimli pil grafiğini inceleyebilir, fareyle grafiğin üzerine gelerek saat/yüzde değişimlerini ve bağlantı moduna duyarlı kalan süreyi görebilirsin. |
| **Kişiselleştirilebilir Fluent Tasarım** | 8 hazır tema (*Olimpos Altını* varsayılan), *Windows Rengi*, dairesel özel renk paleti, 3 logo, Cam / Mica / Düz yüzey seçenekleri ve koyu temalı sistem tepsisi menüsü. |
| **Yüzer Kenar Widget'ı** | İsteğe bağlı açılan, tam ekran oyunlarda otomatik gizlenen, iki aşamalı açılan, sürüklenebilir ve tutamak rengi özelleştirilebilen kenar widget'ı. |
| **Sıfır 3. Parti Bağımlılık** | `0` harici NuGet paketi. Yalnızca .NET 8 ve yerleşik Windows sistem kütüphanelerini (`hid.dll`, `setupapi.dll`, `user32.dll`, `dwmapi.dll`, `xinput1_4.dll`) kullanır. |

---

<a id="cihazlar"></a>
## 🎧 Desteklenen Cihazlar

| Marka / Aile | Desteklenen Modeller & Bağlantı Türleri | Notlar |
| :--- | :--- | :--- |
| **SteelSeries Kablosuz** | **Arctis Nova 3 / 5 / 7 / Pro, GameBuds, Arctis 1 / 7 / 7+**, **Aerox 3 / 5 / 9 Wireless**, **Prime**, **Rival 3 / 650** *(2.4 GHz Dongle, USB Kablo, BLE)* | Tek kart birleştirme; SteelSeries GG açıkken çakışmasız okuma; kapalıyken temiz bekleme kartı |
| **Logitech Kablosuz (HID++ 2.0)** | **Bolt, Unifying, Lightspeed & Nano** alıcılar (*MX Master, G Pro X Superlight, MX Keys, G915 vb.*) + **Logitech G733 / G535 / G533 / G Pro X** kablosuz kulaklıklar | Fare ve klavyeler sabit model listesi gerekmeden dinamik HID++ 2.0 ile otomatik tanınır |
| **Sony DualSense & DualSense Edge** | Bluetooth & USB Kablo | Steam kapalıyken çalışır; çoklu kol destekli *(4-bit donanım, %10 adım)* |
| **Standart USB-IF HID Pil** | USB / Kablosuz HID (`0x0006` / `0x0085`) | Sabit VID/PID gerekmeden salt-okunur otomatik algılama |
| **Genel Bluetooth Cihazları** | Classic BT & Bluetooth LE | Windows PnP pil servisi bildiren tüm cihazlar (`anlık` etiketi + telefon simgesi) |
| **Xbox Oyun Kumandaları** | Xbox Alıcı, Bluetooth, USB Kablo | XInput ve Bluetooth akıllı tekilleştirme |

---

<a id="gizlilik"></a>
## 🔒 Gizlilik, Güvenlik & Ağ Şeffaflığı

SoG's **hiçbir telemetri, analiz veya kişisel veri toplamaz** ve hiçbir üçüncü parti sunucuya bağlanmaz.

**Ayarlar → Genel → Güncellemeler** açıkken yalnızca bu depoya ait şu **2 HTTPS GitHub adresine** bağlanır:

| Adres | Amaç | Ne Gönderilir? |
| :--- | :--- | :--- |
| `https://api.github.com/repos/MEHMETKAAN/SoGs/releases/latest` *(ve GitHub Release varlıkları)* | Yeni uygulama sürümü kontrolü ve `SHA256SUMS` doğrulamalı güncelleme | Yalnızca standart `User-Agent: SoGs/<sürüm>` *(sıfır kişisel veri)* |
| `https://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/devices.json` | Yeni cihaz kataloğunu sessizce eşitleme *(sadece doğrulanmış protokol kimlikleri kabul edilir; asla kod çalıştırmaz)* | Sıfır kişisel veri |

- **Tek Tıkla %100 Çevrimdışı Mod:** Ayarlar'dan otomatik güncelleme anahtarını kapattığında uygulama tek bir ağ isteği dahi göndermez.
- **Güvenli Donanım Erişimi:** Sistem klavyesi ve faresi koleksiyonları (`0x0001/0x0002`, `0x0001/0x0006`, `0x0001/0x0007`) hiçbir zaman açılmaz; aktif USB sorgusu gerektiren markalar için ilk kez açık kullanıcı onayı istenir.
- Ayrıntılı güvenlik politikası için **[SECURITY.md](SECURITY.md)** dosyasına göz atabilirsin.

---

<a id="cihaz-ekle"></a>
## ➕ Yeni Cihaz Desteği & Otomatik Katalog

Henüz desteklenmeyen özel bir 2.4 GHz USB alıcılı cihazın varsa:
1. Uygulamada **Ayarlar → Genel → Gelişmiş → Cihaz bildir** sihirbazını aç *(30 saniye boyunca yalnızca okuyan pasif dinleme yapar; seri no, MAC adresi, bilgisayar ve kullanıcı adı otomatik temizlenir)*.
2. **GitHub** üzerinden **[Yeni Cihaz Desteği İsteği](https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml)** açıp raporu yapıştır *(GitHub hesabın yoksa sihirbaz içindeki ikincil e-posta seçeneğini kullanabilirsin)*.
3. **Otomatik Cihaz Botu** raporu inceler; bilinen protokol ailesindeyse `devices.json` için test edilmiş bir Pull Request açar. Birleştirildiğinde tüm SoG's kullanıcıları yeni `.exe` indirmeden güncel cihaz listesini sessizce alır.

---

## ❓ Sık Sorulan Sorular

<details>
<summary><strong>Neden bazı cihazlar %5, %10 veya %20 adımlarla güncelleniyor?</strong></summary>

SoG's tahmini ara yüzde uydurmaz; doğrudan cihazın çipinin veya Windows Bluetooth servisinin bildirdiği gerçek değeri gösterir. Arctis Nova 3 gibi `%1` raporlayan cihazlarda `59% → 58%`, Aerox serisinde `%5`, DualSense'te `%10`, Android/Samsung Classic Bluetooth (HFP) telefonlarda ise Bluetooth standardı gereği `%20` adımlarla güncellenir.

</details>

<details>
<summary><strong>Tahmini kalan süre ilk açılışta neden görünmüyor?</strong></summary>

Tek bir pil düşüşünden yanıltıcı süre hesabı çıkarmamak için SoG's aynı bağlantı modunda en az **2 gerçek düşüş (3 farklı yüzde seviyesi)** gözlemledikten sonra tahmini kalan süreyi gösterir.

</details>

<details>
<summary><strong>Ayarlar ve pil geçmişi nerede saklanıyor?</strong></summary>

Tüm veriler yalnızca kendi bilgisayarında `%LOCALAPPDATA%\SoGs` klasöründe tutulur (`settings.json`, `cache.json`, `history.json`, `devices.json`).

</details>

<details>
<summary><strong>Komut satırı parametreleri nelerdir?</strong></summary>

- `SoGs.exe --demo` — Örnek cihaz verileriyle önizleme modunda açar.
- `SoGs.exe --diag` — Bağlı HID ve Bluetooth cihazlarının canlı okuma dökümünü yazdırır.

</details>

---

<a id="derleme"></a>
## 🛠️ Kaynaktan Derleme

Gereksinim: **.NET 8 SDK (Windows x64)**

```powershell
# Derle
dotnet build SoGs.sln -c Release

# Tüm birim testlerini çalıştır (74 test, 0 dış bağımlılık)
dotnet run --project tests\SoGs.Tests\SoGs.Tests.csproj -c Release

# Portable.zip, Lightweight.exe ve SHA256SUMS paketlerini üret
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

Katkı kuralları için **[CONTRIBUTING.md](CONTRIBUTING.md)** dosyasına bakabilirsin.

---

<p align="center">
  <a href="CHANGELOG.md">Sürüm Geçmişi</a> ·
  <a href="CONTRIBUTING.md">Katkıda Bulun</a> ·
  <a href="SECURITY.md">Güvenlik</a> ·
  <a href="THIRD-PARTY-NOTICES.md">Açık Kaynak Bildirimleri</a> ·
  <a href="https://github.com/MEHMETKAAN/SoGs/issues">Sorun / Cihaz Bildir</a> ·
  <a href="LICENSE">MIT Lisansı</a>
</p>

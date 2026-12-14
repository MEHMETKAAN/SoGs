<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's" width="100%">
</p>

<h1 align="center">SoG's</h1>

<p align="center">
  Windows 10 ve 11'de kulaklık, fare, oyun kolu ve Bluetooth cihazlarının şarjını sistem tepsisinden takip et.
</p>

<p align="center">
  <a href="README.md"><strong>Türkçe</strong></a> &nbsp;·&nbsp; <a href="README.en.md">English</a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/github/v/release/MEHMETKAAN/SoGs?style=for-the-badge&label=S%C3%BCr%C3%BCm&color=F5BE41&labelColor=161311" alt="Son Sürüm"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/releases"><img src="https://img.shields.io/github/downloads/MEHMETKAAN/SoGs/total?style=for-the-badge&label=%C4%B0ndirme&color=38BDF8&labelColor=161311" alt="Toplam İndirme"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/MEHMETKAAN/SoGs/ci.yml?branch=main&style=for-the-badge&label=CI&labelColor=161311" alt="CI"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?style=for-the-badge&labelColor=161311" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/NuGet-0%20Paket-34D399?style=for-the-badge&labelColor=161311" alt="0 NuGet">
  <a href="LICENSE"><img src="https://img.shields.io/badge/Lisans-GPL--3.0-94A3B8?style=for-the-badge&labelColor=161311" alt="GPL-3.0"></a>
</p>

<p align="center">
  <a href="#indir"><strong>İndir</strong></a> &nbsp;·&nbsp;
  <a href="#ozellikler">Özellikler</a> &nbsp;·&nbsp;
  <a href="#gorunum">Görünüm</a> &nbsp;·&nbsp;
  <a href="#cihazlar">Cihazlar</a> &nbsp;·&nbsp;
  <a href="#gizlilik">Gizlilik</a> &nbsp;·&nbsp;
  <a href="#derleme">Geliştiriciler</a>
</p>

<br>

<p align="center">
  <img src="docs/images/showcase-hero.png" alt="SoG's ana panel, yüzer kenar widget'ı ve düşük pil bildirimi" width="100%">
</p>

<p align="center">
  <em>SteelSeries, Logitech, DualSense, Bluetooth ve Xbox cihazların için ayrı ayrı ağır yazılımlar kurmana gerek yok.<br>SoG's sistem tepsisinde sessizce durur; tek tıkla ya da <code>Ctrl + Alt + B</code> ile açılır.</em>
</p>

<br>

<a id="indir"></a>
## İndir

En güncel sürümü [Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest) sayfasından ya da doğrudan aşağıdaki bağlantılardan indirebilirsin.

| Sürüm | Boyut | Kurulum Gereksinimi | Hangisini Seçmeliyim? | İndir |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Önerilen)* | ~64 MB | Gerekmez | İndir, arşivden çıkar, çalıştır. Başka hiçbir şey kurmana gerek kalmaz. | [**İndir (.zip)**](https://github.com/MEHMETKAAN/SoGs/releases/latest/download/SoGs-v1.3.0-Portable.zip) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | Bilgisayarında .NET 8 zaten kuruluysa en küçük tek dosya sürümü. | [**İndir (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/latest/download/SoGs-v1.3.0-Lightweight.exe) |

> [!NOTE]
> **Windows SmartScreen uyarısı çıkarsa:** SoG's henüz kod imza sertifikasına sahip değil *(SignPath Foundation açık kaynak imza başvurusu inceleme aşamasında)*. Windows *"kişisel bilgisayarınızı korudu"* ekranını gösterirse **Ek bilgi > Yine de çalıştır** diyerek açabilirsin. Tüm sürümler GitHub Actions üzerinde açık kaynak koddan üretilir ve `SHA256SUMS` dosyasıyla doğrulanabilir.

<br>

<a id="ozellikler"></a>
## Neden SoG's?

<table>
  <tr>
    <td width="50%" valign="top">
      <strong>Tek kartta birleşir</strong><br>
      Aynı fareyi ya da kulaklığı kablo, 2.4 GHz dongle ve Bluetooth arasında geçirdiğinde çift kart açılmaz. Verdiğin özel isim, sabitleme ve düşük pil uyarısı aynen korunur.
    </td>
    <td width="50%" valign="top">
      <strong>Steam kapalıyken bile DualSense</strong><br>
      PS5 DualSense ve DualSense Edge kollarını salt okunur HID üzerinden okur. Steam'in açık olmasına gerek yoktur; birden fazla kolu ayrı ayrı gösterir.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <strong>Oyunlarda yoluna çıkmaz</strong><br>
      Tam ekran oyunlarda görsel bildirimler ve kenar widget'ı gizlenir, kısayol oyunu aşağı atmaz. Düşük pil sesi ise kulaklıktan çalmaya devam eder; böylece oyunun bölünmeden şarjının azaldığını hemen anlarsın.
    </td>
    <td width="50%" valign="top">
      <strong>Güncellemeler sessiz ve güvenli</strong><br>
      Yeni cihazlar (<code>devices.json</code>), diller (<code>locales.json</code>) ve temalar (<code>themes.json</code>) yeni <code>.exe</code> indirmeden arka planda güncellenir. İstersen uygulama güncellemeleri de arka planda SHA-256 ile doğrulanıp sonraki açılışta sessizce kurulur.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <strong>Sistemi yormaz</strong><br>
      İçinde tek bir üçüncü parti NuGet paketi yoktur. Yalnızca .NET 8 ve Windows'un kendi sistem kütüphanelerini kullanır; taşınabilir sürüm yaklaşık 106 MB bellek harcar.
    </td>
    <td width="50%" valign="top">
      <strong>Temiz kapalı ve gizli cihazlar</strong><br>
      Kapalı cihazlarda eski pil yüzdeleri ve gri çubuklar kalmaz. Görmek istemediğin telefon ya da hoparlörleri gizlediğinde arka planda hiç sorgulanmaz.
    </td>
  </tr>
</table>

<br>

<a id="gorunum"></a>
## Görünüm ve kişiselleştirme

8 hazır renk teması, Windows vurgu rengi desteği, dairesel özel renk paleti, 3 seçilebilir logo ve Cam / Windows Mica / Düz yüzey seçenekleriyle paneli masaüstüne uydurabilirsin.

<p align="center">
  <img src="docs/images/showcase-themes.png" alt="SoG's 8 tema, 3 logo ve dairesel özel renk paleti" width="100%">
</p>

<br>

## Pil geçmişi ve akıllı takip

Herhangi bir cihaz kartına tıkladığında son 24 saatin pil eğrisini görürsün. Fareyi grafiğin üzerinde gezdirerek saat bazlı değişimleri inceleyebilir, kablolu ya da kablosuz kullanıma göre tahmini kalan süreyi takip edebilirsin.

<p align="center">
  <img src="docs/images/showcase-details.png" alt="SoG's 24 saatlik pil geçmişi grafiği, tek kart birleştirme ve sessiz katalog" width="100%">
</p>

<br>

<a id="cihazlar"></a>
## Desteklenen cihazlar

| Marka / Aile | Bağlantı Türleri | Notlar |
| :--- | :--- | :--- |
| **SteelSeries Kablosuz** | 2.4 GHz Dongle, USB Kablo, Bluetooth LE | Arctis Nova, Arctis, GameBuds, Aerox, Prime ve Rival serileri. SteelSeries GG açıkken çakışmadan okur. |
| **Logitech (HID++ 2.0)** | Bolt, Unifying, Lightspeed, Nano, G Kulaklıklar | Fare ve klavyeler sabit model listesi gerekmeden dinamik HID++ 2.0 ile otomatik tanınır. |
| **Sony DualSense & Edge** | Bluetooth, USB Kablo | Steam kapalıyken çalışır; çoklu kol destekler (donanım gereği %10 adımlı). |
| **Standart USB-IF HID Pil** | USB / Kablosuz HID (`0x0006` / `0x0085`) | Standart HID pil raporu gönderen tüm cihazları otomatik algılar. |
| **Genel Bluetooth Cihazları** | Classic BT, Bluetooth LE | Windows Bluetooth pil bilgisini bildiren kulaklık, fare, klavye ve telefonlar (`anlık` göstergeli). |
| **Xbox Oyun Kumandaları** | Xbox Alıcı, Bluetooth, USB Kablo | XInput ve Bluetooth arasında çift kart oluşmasını engeller. |

<details>
<summary><strong>Katalogdaki tüm SteelSeries ve Logitech modellerini gör</strong></summary>

- **SteelSeries Kulaklıklar:** Arctis Nova 3 Wireless, Arctis Nova 5 Wireless, Arctis Nova 7 Wireless (tüm varyantlar), Arctis Nova Pro Wireless, Arctis GameBuds, Arctis 7+, Arctis 1 Wireless, Arctis 7 Wireless.
- **SteelSeries Fareler:** Aerox 3 Wireless, Aerox 5 Wireless, Aerox 9 Wireless, Prime Wireless, Prime Mini Wireless, Rival 3 Wireless, Rival 650 Wireless.
- **Logitech Alıcılar (HID++ 2.0):** Tüm Bolt, Unifying, Lightspeed ve Nano alıcılara bağlı fare ve klavyeler (MX Master, MX Anywhere, MX Keys, G Pro X Superlight, G502 X, G915 ve daha fazlası).
- **Logitech Kablosuz Kulaklıklar:** G733, G535, G533, G933, G935, G435, Pro X Wireless, Pro X 2 Lightspeed.

Tam ve güncel liste kök dizindeki [devices.json](devices.json) dosyasındadır.

</details>

<br>

## Yeni cihaz ekleme

Kendi 2.4 GHz USB alıcısıyla çalışan bir cihazın henüz görünmüyorsa:

1. Uygulamada **Ayarlar > Genel > Gelişmiş > Cihaz bildir** sihirbazını aç. Sihirbaz 30 saniye boyunca yalnızca okuyan pasif dinleme yapar; seri numarası, MAC adresi, bilgisayar ve kullanıcı adını otomatik temizler.
2. [Yeni Cihaz İsteği](https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml) açıp oluşturulan raporu yapıştır *(GitHub hesabın yoksa sihirbaz içindeki e-posta seçeneğini de kullanabilirsin)*.
3. Otomatik cihaz botu raporu inceler; bilinen marka ailesindeyse `devices.json` için test edilmiş bir Pull Request hazırlar. Onaylandığında yeni `.exe` beklemeden tüm kullanıcılara sessizce ulaşır.

<br>

<a id="gizlilik"></a>
## Gizlilik ve internet kullanımı

SoG's seni izlemez, analiz toplamaz, üçüncü parti sunuculara bağlanmaz. **Ayarlar > Genel > Güncellemeler** açıkken yalnızca bu GitHub deposundaki adreslere HTTPS üzerinden erişir:

| Adres | Ne için kullanılır? | Gönderilen veri |
| :--- | :--- | :--- |
| `api.github.com/repos/MEHMETKAAN/SoGs/releases/latest` | Yeni sürüm kontrolü ve `SHA256SUMS` doğrulamalı güncelleme | Yalnızca uygulama sürüm başlığı (`SoGs/1.3.0`) |
| `raw.githubusercontent.com/MEHMETKAAN/SoGs/main/devices.json` | Yeni eklenen cihaz modellerini sessizce eşitleme | Hiçbir veri gönderilmez |
| `raw.githubusercontent.com/MEHMETKAAN/SoGs/main/locales.json` & `themes.json` | Yeni dil çevirilerini ve renk temalarını sessizce eşitleme | Hiçbir veri gönderilmez |

- **Tamamen çevrimdışı mod:** Ayarlar'daki güncelleme anahtarını kapattığında uygulama tek bir ağ isteği bile yapmaz.
- **Güvenli donanım erişimi:** Sistem klavyesi ve faresi HID koleksiyonları (`0x0001/0x0002`, `0x0001/0x0006`, `0x0001/0x0007`) asla açılmaz. Aktif USB sorgusu gereken markalarda ilk kez senden açık onay istenir.
- Ayrıntılar ve güvenlik açığı bildirimi için [SECURITY.md](SECURITY.md) dosyasına göz atabilirsin.

<br>

## Sık sorulan sorular

<details>
<summary><strong>Bazı cihazların şarjı neden %5, %10 ya da %20'şer atlıyor?</strong></summary>

SoG's ara yüzde uydurmaz, cihazın donanımının ya da Windows Bluetooth servisinin bildirdiği gerçek değeri gösterir. Arctis Nova 3 gibi cihazlar `%1` adımlı raporlarken Aerox serisi `%5`, DualSense `%10`, Android/Samsung Classic Bluetooth telefonlar ise HFP standardı gereği `%20` adımlarla güncellenir.

</details>

<details>
<summary><strong>Tahmini kalan süre ilk açılışta neden görünmüyor?</strong></summary>

Tek bir pil düşüşünden yanıltıcı saat tahmini çıkarmamak için SoG's aynı bağlantı modunda en az iki gerçek düşüş (üç farklı yüzde seviyesi) gözlemledikten sonra tahmini süreyi gösterir.

</details>

<details>
<summary><strong>Ayarlar ve pil geçmişi nerede saklanıyor?</strong></summary>

Tüm veriler yalnızca kendi bilgisayarında `%LOCALAPPDATA%\SoGs` klasöründe tutulur (`settings.json`, `cache.json`, `history.json`, `devices.json`).

</details>

<details>
<summary><strong>Komut satırı parametreleri nelerdir?</strong></summary>

- `SoGs.exe --demo` : Örnek cihaz verileriyle önizleme modunda açar.
- `SoGs.exe --diag` : Bağlı HID ve Bluetooth cihazlarının canlı okuma dökümünü yazdırır.

</details>

<br>

<a id="derleme"></a>
## Kaynaktan derleme

Gereksinim: **.NET 8 SDK (Windows x64)**

```powershell
# Projeyi derle
dotnet build SoGs.sln -c Release

# 84 birim testini çalıştır (0 harici paket)
dotnet run --project tests\SoGs.Tests\SoGs.Tests.csproj -c Release

# Portable.zip, Lightweight.exe ve SHA256SUMS paketlerini üret
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

Katkı kuralları için [CONTRIBUTING.md](CONTRIBUTING.md) dosyasına bakabilirsin.

<br>

<p align="center">
  <a href="CHANGELOG.md">Sürüm Geçmişi</a> &nbsp;·&nbsp;
  <a href="CONTRIBUTING.md">Katkıda Bulun</a> &nbsp;·&nbsp;
  <a href="SECURITY.md">Güvenlik</a> &nbsp;·&nbsp;
  <a href="THIRD-PARTY-NOTICES.md">Açık Kaynak Bildirimleri</a> &nbsp;·&nbsp;
  <a href="https://github.com/MEHMETKAAN/SoGs/issues">Sorun / Cihaz Bildir</a> &nbsp;·&nbsp;
  <a href="LICENSE">GPL-3.0 Lisansı</a>
</p>

<p align="center">
  <sub>Copyright © 2026 MEHMETKAAN · GNU General Public License v3.0 altında açık kaynaklıdır.</sub>
</p>

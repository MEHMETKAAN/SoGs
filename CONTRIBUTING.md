# SoG's Katkı Rehberi (Contributing)

SoG's, GNU GPL-3.0 altında açık kaynaklı bir Windows 10/11 kablosuz cihaz pil takip uygulamasıdır. Katkılar her zaman memnuniyetle karşılanır!

## 1. Kod Yazmadan Katkıda Bulunma

`v1.3.0` itibarıyla yeni cihaz, yeni dil veya yeni renk teması eklemek için tek bir JSON dosyasını güncellemek yeterlidir. Onaylanıp birleştirildiğinde tüm kullanıcıların uygulaması yeni `.exe` indirmeden değişikliği sessizce alır.

### Yeni Cihaz Ekleme (`devices.json`)
1. Kök dizindeki [`devices.json`](devices.json) dosyasında `catalogVersion` değerini 1 artırın.
2. Mevcut bir marka ailesi (SteelSeries, Logitech HID++ 2.0) için yeni modelin `pids`, `protocol`, `kind`, `connection` alanlarını ekleyin.
3. Birim testlerini çalıştırın ve Pull Request açın.

### Yeni Dil veya Çeviri Ekleme (`locales.json`)
1. Kök dizindeki [`locales.json`](locales.json) dosyasında `catalogVersion` değerini 1 artırın.
2. `languages` dizisine yeni dil bloğu ekleyin (`code`, `nativeName`, `percentPrefix`, `strings` — İngilizce `"en"` bloğunu şablon olarak kopyalayabilirsiniz).
3. Tüm `{0}`, `{1}` yer tutucularını koruduğunuzdan emin olun; birim testlerini çalıştırıp Pull Request açın.

### Yeni Renk Teması Ekleme (`themes.json`)
1. Kök dizindeki [`themes.json`](themes.json) dosyasında `catalogVersion` değerini 1 artırın.
2. `themes` dizisine benzersiz `id`, `#RRGGBB` formatında `hex`, `glowHex`, `darkGlassHex` ve yerelleştirilmiş `names` / `descriptions` ekleyin.

## 2. Kod Değişikliği Kuralları
- **Sıfır 3. parti NuGet bağımlılığı:** `src/` ve `tests/` içinde harici `<PackageReference>` eklenmez.
- **Güvenli HID erişimi:** Tüm aktif USB HID sorguları `HidGate` üzerinden geçmeli, sistem fare/klavye koleksiyonlarını (`0x0001/0x0002`, `0x0001/0x0006`, `0x0001/0x0007`) kesinlikle açmamalı ve ilk kez marka izni (`IsVendorAllowed`) istemelidir.
- **Ağ sınırları:** Tüm ağ çağrıları `UpdateService.IsAllowedHost` üzerinden yalnızca `MEHMETKAAN/SoGs` GitHub adresleriyle sınırlıdır.
- **Testler:** Yeni davranış veya hata düzeltmeleri için `tests/SoGs.Tests/` altına birim testi ekleyin.

## 3. Yerel Derleme ve Test
```powershell
dotnet build SoGs.sln -c Release
dotnet run --project tests/SoGs.Tests/SoGs.Tests.csproj -c Release
powershell -ExecutionPolicy Bypass -File tools/publish.ps1
```

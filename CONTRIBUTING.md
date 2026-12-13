# SoG's Katkı Rehberi (Contributing)

SoG's açık kaynaklı bir Windows 10/11 pil takip uygulamasıdır. Katkılar her zaman memnuniyetle karşılanır!

## 1. Yeni Cihaz Ekleme (Kod Yazmadan!)
Mevcut bir marka ailesine (SteelSeries, Logitech HID++ 2.0) yeni bir model eklemek için yalnızca kök dizindeki [`devices.json`](devices.json) dosyasını güncellemek yeterlidir:
1. `catalogVersion` numarasını 1 artır.
2. Yeni cihazın `pids`, `protocol`, `kind`, `connection` bilgilerini ekle.
3. Yerel testleri çalıştır: `dotnet run --project tests/SoGs.Tests/SoGs.Tests.csproj -c Release`
4. Pull Request aç — GitHub Actions CI otomatik olarak şema ve test doğrulamasını çalıştıracaktır.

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

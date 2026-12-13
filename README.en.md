<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's — Windows Peripheral Battery Monitor" width="100%">
</p>

<h1 align="center">⚡ SoG's</h1>

<p align="center">
  <strong>Lightweight, open-source, zero-dependency, zero-telemetry wireless peripheral battery monitor for Windows 10 &amp; 11.</strong>
</p>

<p align="center">
  <a href="README.md">Türkçe</a> · <a href="README.en.md"><strong>English</strong></a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/github/v/release/MEHMETKAAN/SoGs?style=for-the-badge&label=Release&color=F5BE41&labelColor=161311" alt="Latest Release"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/releases"><img src="https://img.shields.io/github/downloads/MEHMETKAAN/SoGs/total?style=for-the-badge&label=Downloads&color=38BDF8&labelColor=161311" alt="Total Downloads"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/MEHMETKAAN/SoGs/ci.yml?branch=main&style=for-the-badge&label=CI&labelColor=161311" alt="CI Status"></a>
  <img src="https://img.shields.io/badge/Dependencies-0%20NuGet-FB923C?style=for-the-badge&labelColor=161311" alt="0 NuGet">
  <img src="https://img.shields.io/badge/Telemetry-None-34D399?style=for-the-badge&labelColor=161311" alt="Zero Telemetry">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-94A3B8?style=for-the-badge&labelColor=161311" alt="MIT License"></a>
</p>

<p align="center">
  <a href="#download">Download</a> ·
  <a href="#features">Features</a> ·
  <a href="#supported-devices">Supported Devices</a> ·
  <a href="#privacy">Privacy &amp; Network</a> ·
  <a href="#add-device">Add a Device</a> ·
  <a href="#build">Developers</a>
</p>

---

<a id="download"></a>
## ⬇️ Download

Download the latest build from **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)** or directly below:

| Edition | Size | Requirement | Best For | Download |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Recommended)* | ~64 MB | None (self-contained) | Most users — extract and run low-RAM `SoGs.exe` directly | [**Download (.zip)**](https://github.com/MEHMETKAAN/SoGs/releases/latest/download/SoGs-v1.2.0-Portable.zip) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | Smallest single-file binary if .NET 8 is already installed | [**Download (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/latest/download/SoGs-v1.2.0-Lightweight.exe) |

<details>
<summary><strong>Windows SmartScreen notice</strong></summary>

SoG's is an independent open-source project and is not yet code-signed *(SignPath Foundation open-source code signing application is planned)*. If Windows displays *"Windows protected your PC"*, click **More info → Run anyway**. Every release is built reproducibly from public source via GitHub Actions and ships with `SHA256SUMS` verification hashes.

</details>

---

## 🖼️ Interface

<p align="center">
  <img src="docs/images/panel-preview.png" alt="SoG's Panel Preview" width="520">
</p>

> Left-click the system tray icon or press **`Ctrl + Alt + B`** *(customizable in Settings)* from any window to toggle the panel.

---

<a id="features"></a>
## ✨ Features

- **Single-Card Transport Merging:** Switching between USB Cable, 2.4 GHz Dongle, and Bluetooth keeps one unified card with your custom name, pin, and alert threshold intact.
- **Data-Driven Multi-Brand Catalog ([`devices.json`](devices.json)):** Supports the full **SteelSeries wireless family** (*Aerox 3/5/9, Arctis Nova 3/5/7/Pro, GameBuds, Prime, Rival*) and dynamic **Logitech HID++ 2.0** (*Bolt, Unifying, Lightspeed, Nano* + *Logitech G headsets*) alongside DualSense, USB-IF HID Battery, Bluetooth, and Xbox.
- **Silent Catalog Sync & SHA-256 GitHub Updater:** New models added to `devices.json` sync silently without re-downloading `.exe`. App updates come strictly from `github.com/MEHMETKAAN/SoGs` with mandatory `SHA256SUMS` verification *(disable with one switch in Settings for 100% offline mode)*.
- **DualSense Bluetooth Without Steam:** Reads DualSense and DualSense Edge battery via read-only HID reports even when Steam is closed, supporting multiple controllers simultaneously.
- **Live Bluetooth Badge, Phone Icon & Other Devices Drawer:** Shows a `live` badge strictly on OS-pushed connected Bluetooth devices, a dedicated phone icon, `⚡ Charging` below 100% (`Full` at 100%), and a collapsed `Other connected devices` drawer for wireless devices that do not report battery data.
- **24-Hour Interactive Battery Chart & ETA:** Click any card for a hoverable 24-hour battery chart and transport-aware remaining time estimates.
- **Customizable Fluent UI:** 8 built-in themes (*Olympus Gold* default), *Windows Accent*, custom HSV color wheel, 3 logos, Glass / Mica / Solid surfaces, dark Fluent tray menu, and an optional fullscreen-aware edge widget.
- **Zero Third-Party Packages:** `0` NuGet dependencies — built purely on .NET 8 and native Windows APIs (`hid.dll`, `setupapi.dll`, `user32.dll`, `dwmapi.dll`, `xinput1_4.dll`).

---

<a id="supported-devices"></a>
## 🎧 Supported Devices

| Family | Supported Models & Transports | Notes |
| :--- | :--- | :--- |
| **SteelSeries Wireless** | **Arctis Nova 3 / 5 / 7 / Pro, GameBuds, Arctis 1 / 7 / 7+**, **Aerox 3 / 5 / 9 Wireless**, **Prime**, **Rival 3 / 650** *(2.4 GHz Dongle, USB, BLE)* | Seamless dongle ↔ wired ↔ BT merge; resilient alongside SteelSeries GG |
| **Logitech Wireless (HID++ 2.0)** | **Bolt, Unifying, Lightspeed & Nano** receivers (*MX Master, G Pro X Superlight, MX Keys, G915, etc.*) + **Logitech G733 / G535 / G533 / G Pro X** headsets | Zero hardcoded mouse/keyboard PIDs via dynamic HID++ 2.0 feature discovery |
| **Sony DualSense & DualSense Edge** | Bluetooth & USB Cable | Works without Steam; multi-controller support *(4-bit hardware, 10% step)* |
| **Standard USB-IF HID Battery** | USB / Wireless HID (`0x0006` / `0x0085`) | Read-only auto-discovery with zero hardcoded VID/PID |
| **Generic Bluetooth Battery** | Classic BT & BLE | Reads Windows PnP battery property (`live` badge + phone icon) |
| **Xbox Controllers** | Xbox Wireless, Bluetooth, USB | Smart XInput ↔ Bluetooth deduplication |

---

<a id="privacy"></a>
## 🔒 Privacy, Security & Network Transparency

SoG's collects **zero telemetry, zero analytics, and zero personal data**.

When **Automatic updates & device catalog** is enabled in Settings, SoG's connects **strictly over HTTPS** to only two endpoints belonging to this repository:

| Endpoint | Purpose | Data Sent |
| :--- | :--- | :--- |
| `https://api.github.com/repos/MEHMETKAAN/SoGs/releases/latest` *(and GitHub Release assets)* | Version check & `SHA256SUMS`-verified self-update | Standard `User-Agent: SoGs/<version>` only |
| `https://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/devices.json` | Silent device catalog updates *(strict protocol allowlist; never executes code)* | None |

- **1-Click 100% Offline Mode:** Toggle off automatic updates in Settings and SoG's makes zero network requests.
- **Hardware Safety:** System mouse and keyboard HID collections (`0x0001/0x0002`, `0x0001/0x0006`, `0x0001/0x0007`) are never opened; active vendor queries require one-time user consent.
- See **[SECURITY.md](SECURITY.md)** for full details and vulnerability reporting.

---

<a id="add-device"></a>
## ➕ Requesting New Devices & Automated Catalog

If you own a wireless 2.4 GHz peripheral not yet listed:
1. Open **Settings → General → Advanced → Report a device** *(30-second read-only passive listener that automatically strips serial numbers, Bluetooth MACs, PC name, and Windows username)*.
2. Submit a **[New Device Request](https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml)** on GitHub *(or use the subtle email fallback inside the wizard if you do not have a GitHub account)*.
3. Our automated **Device Report Bot** inspects the sanitized report and opens a tested `devices.json` Pull Request for supported protocol families — once merged, every SoG's installation picks up the new device silently without needing a new `.exe`.

---

<a id="build"></a>
## 🛠️ Build From Source

Requires **.NET 8 SDK (Windows x64)**:

```powershell
# Build
dotnet build SoGs.sln -c Release

# Run all unit tests (74 tests, 0 external packages)
dotnet run --project tests\SoGs.Tests\SoGs.Tests.csproj -c Release

# Publish Portable.zip, Lightweight.exe, and SHA256SUMS
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

See **[CONTRIBUTING.md](CONTRIBUTING.md)** for contribution guidelines.

---

<p align="center">
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="CONTRIBUTING.md">Contributing</a> ·
  <a href="SECURITY.md">Security</a> ·
  <a href="THIRD-PARTY-NOTICES.md">Third-Party Notices</a> ·
  <a href="https://github.com/MEHMETKAAN/SoGs/issues">Report Issue / Request Device</a> ·
  <a href="LICENSE">MIT License</a>
</p>

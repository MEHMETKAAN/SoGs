<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's — Windows Peripheral Battery Monitor" width="100%">
</p>

<h1 align="center">⚡ SoG's</h1>

<p align="center">
  <strong>Lightweight, open-source, zero-dependency wireless peripheral battery monitor for Windows 10 &amp; 11.</strong>
</p>

<p align="center">
  <a href="README.md">Türkçe</a> · <a href="README.en.md"><strong>English</strong></a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/badge/Release-v1.2.0-F5BE41?style=for-the-badge&labelColor=161311" alt="v1.2.0"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/MEHMETKAAN/SoGs/ci.yml?branch=main&style=for-the-badge&label=CI&labelColor=161311" alt="CI Status"></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=for-the-badge&labelColor=161311" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/.NET%208-WPF-7C3AED?style=for-the-badge&labelColor=161311" alt=".NET 8 WPF">
  <img src="https://img.shields.io/badge/Dependencies-0%20NuGet-FB923C?style=for-the-badge&labelColor=161311" alt="0 NuGet">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-94A3B8?style=for-the-badge&labelColor=161311" alt="MIT License"></a>
</p>

---

## ⬇️ Download

Get the latest release from **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)** or directly below:

| Edition | Size | Requirement | Best For | Download |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Recommended)* | ~64 MB | None (self-contained) | Most users — extract and run low-RAM `SoGs.exe` directly | [**Download (.zip)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.2.0/SoGs-v1.2.0-Portable.zip) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | Smallest single-file binary if .NET 8 is already installed | [**Download (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.2.0/SoGs-v1.2.0-Lightweight.exe) |

> Zero third-party packages and zero telemetry. Connects strictly to `github.com/MEHMETKAAN/SoGs` for optional SHA-256 verified updates and silent `devices.json` catalog sync — disable in Settings for 100% offline mode.

---

## 🖼️ Interface

<p align="center">
  <img src="docs/images/panel-preview.png" alt="SoG's Panel Preview" width="520">
</p>

> Left-click the tray icon or press **`Ctrl + Alt + B`** *(customizable in Settings)* from any window to toggle the panel.

---

## ✨ Features

- **Single-Card Transport Merging:** Switching between USB Cable, 2.4 GHz Dongle, and Bluetooth keeps one unified card with your custom name, pin, and alert threshold intact.
- **Data-Driven `devices.json` Catalog & Silent Sync:** Covers the full **SteelSeries wireless family** (*Aerox 3/5/9, Arctis Nova 3/5/7/Pro, GameBuds, Prime, Rival*) and dynamic **Logitech HID++ 2.0** (*Bolt, Unifying, Lightspeed, Nano* + *Logitech G headsets*). New models added to `devices.json` sync silently without waiting for a new `.exe`.
- **Zero-NuGet GitHub Auto-Updater:** Checks `github.com/MEHMETKAAN/SoGs` releases, verifies every download against `SHA256SUMS` before replacing the executable, and can be switched off completely in Settings.
- **DualSense Bluetooth Without Steam:** Reads DualSense and DualSense Edge battery via read-only HID reports even when Steam is closed, supporting multiple controllers at once.
- **Live Bluetooth Badge, Phone Icon & Other Devices Drawer:** Displays a `live` badge strictly on OS-pushed connected Bluetooth devices, a dedicated phone icon, `⚡ Charging` below 100% (`Full` at 100%), and a collapsed `Other connected devices` drawer for wireless devices that do not report battery telemetry.
- **24-Hour Battery Chart & ETA:** Click any card for an interactive 24-hour battery graph with hover tooltips and transport-aware remaining time estimates.
- **Customizable Themes & Surfaces:** 8 color themes (*Olympus Gold*, *Olympus Purple*, *Ice Blue*, *Emerald*, etc.), *Windows Accent*, custom color wheel, 3 logos, Glass / Mica / Solid surfaces, and a dark Fluent tray menu.
- **Floating Edge Widget & Automated Device Reporting:** Optional fullscreen-aware edge widget, interactive first-run tour, and a 4-step passive read-only HID report wizard backed by our automated GitHub device-catalog bot.

---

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

## 🛠️ Build From Source

Requires **.NET 8 SDK (Windows x64)**:

```powershell
# Build
dotnet build SoGs.sln

# Run all unit tests (74 tests, 0 external packages)
dotnet run --project tests\SoGs.Tests

# Publish Portable.zip, Lightweight.exe, and SHA256SUMS
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

---

<p align="center">
  <a href="CHANGELOG.md">Changelog</a> · <a href="CONTRIBUTING.md">Contributing</a> · <a href="SECURITY.md">Security</a> · <a href="THIRD-PARTY-NOTICES.md">Third-Party Notices</a> · <a href="https://github.com/MEHMETKAAN/SoGs/issues">Report Issue / Request Device</a> · <a href="LICENSE">MIT License</a>
</p>

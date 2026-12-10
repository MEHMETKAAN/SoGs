<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's — Windows Peripheral Battery Monitor" width="100%">
</p>

<h1 align="center">⚡ SoG's</h1>

<p align="center">
  <strong>100% offline, zero-dependency native Windows 10/11 wireless peripheral battery monitor.</strong>
</p>

<p align="center">
  <a href="README.md">Türkçe</a> · <a href="README.en.md"><strong>English</strong></a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/badge/Release-v1.0.0-F5BE41?style=for-the-badge&labelColor=161311" alt="v1.0.0"></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=for-the-badge&labelColor=161311" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/.NET%208-WPF-7C3AED?style=for-the-badge&labelColor=161311" alt=".NET 8 WPF">
  <img src="https://img.shields.io/badge/Network-100%25%20Offline-34D399?style=for-the-badge&labelColor=161311" alt="100% Offline">
  <img src="https://img.shields.io/badge/Dependencies-0%20NuGet-FB923C?style=for-the-badge&labelColor=161311" alt="Zero Dependencies">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-94A3B8?style=for-the-badge&labelColor=161311" alt="MIT License"></a>
</p>

---

## ⬇️ Download

Download the latest binaries from **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)**:

| Edition | Size | Requirement | Best For | Download |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Recommended)* | ~163 MB | None (self-contained) | Most users — download and run immediately | [**Download (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.0.0/SoGs-v1.0.0-Portable.exe) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | Users who already have .NET 8 installed | [**Download (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.0.0/SoGs-v1.0.0-Lightweight.exe) |

> SoG's never connects to the internet, collects zero telemetry, and contains zero third-party packages.

---

## 🖼️ Interface

<p align="center">
  <img src="docs/images/panel-preview.png" alt="SoG's Panel Preview" width="540">
</p>

> Left-click the tray icon or press **`Ctrl + Alt + B`** *(customizable in Settings)* from any window to toggle the flyout panel.

---

## ✨ Key Features

- **Smart Single-Card Merging:** Switching a device between USB Cable, 2.4 GHz Dongle, and Bluetooth keeps it in one unified card while preserving custom names, pins, and alert thresholds.
- **DualSense Bluetooth Without Steam:** Uses read-only HID reports to read PS5 DualSense battery even when Steam is closed, with multi-controller support.
- **Interactive 24h Battery Sparkline & ETA:** Click any card to inspect its 24-hour battery curve with hover crosshair tooltips and transport-aware remaining time estimates.
- **Full Visual Customization:** 8 curated presets (*Olympus Gold*, *Olympus Purple*, *Ice Blue*, *Emerald*, etc.), *Windows Accent*, circular **Custom Color** wheel, 3 selectable logos, Glass/Mica/Solid surfaces, dark Fluent tray menu, and customizable global hotkey.
- **Frozen Hidden Devices:** Hide unwanted Bluetooth devices (phones, speakers) so they stay completely frozen — never polled, never logged, never triggering notifications.
- **Offline Device ID Export:** Copy a sanitized hardware ID summary offline from `Settings → General` to request support for new 2.4 GHz dongles.

---

## 🎧 Supported Devices

| Device | Transports | Resolution | Notes |
| :--- | :--- | :---: | :--- |
| **SteelSeries Arctis Nova 3 Wireless** | 2.4 GHz Dongle, USB Cable | **1%** | Seamless dongle ↔ wired card merge |
| **SteelSeries Aerox 3 Wireless** | 2.4 GHz Dongle, USB Cable, Bluetooth LE | **5%** *(hardware step)* | Resilient alongside SteelSeries GG traffic |
| **Sony DualSense (PS5)** | Bluetooth, USB Cable | **10%** *(4-bit hardware)* | Works without Steam; multi-DualSense support |
| **Generic Bluetooth Battery Devices** | Classic BT & BLE | **1%** *(device-dependent)* | Reads standard Windows PnP battery property |
| **Xbox Controllers** | Xbox Wireless, Bluetooth, USB | **4-level / 1%** | Smart XInput ↔ Bluetooth deduplication |

---

## 🛠️ Build From Source

Requires **.NET 8 SDK (Windows x64)**:

```powershell
dotnet build SoGs.sln
dotnet run --project tests\SoGs.Tests
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

---

<p align="center">
  <a href="CHANGELOG.md">Changelog</a> · <a href="https://github.com/MEHMETKAAN/SoGs/issues">Report Issue / Request Device</a> · <a href="LICENSE">MIT License</a>
</p>

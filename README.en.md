<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's — Windows Peripheral Battery Monitor" width="100%">
</p>

<h1 align="center">⚡ SoG's</h1>

<p align="center">
  <strong>Lightweight, 100% offline, zero-dependency wireless peripheral battery monitor for Windows 10 &amp; 11.</strong>
</p>

<p align="center">
  <a href="README.md">Türkçe</a> · <a href="README.en.md"><strong>English</strong></a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/badge/Release-v1.1.0-F5BE41?style=for-the-badge&labelColor=161311" alt="v1.1.0"></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?style=for-the-badge&labelColor=161311" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/.NET%208-WPF-7C3AED?style=for-the-badge&labelColor=161311" alt=".NET 8 WPF">
  <img src="https://img.shields.io/badge/Network-100%25%20Offline-34D399?style=for-the-badge&labelColor=161311" alt="100% Offline">
  <img src="https://img.shields.io/badge/Dependencies-0%20NuGet-FB923C?style=for-the-badge&labelColor=161311" alt="0 NuGet">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-94A3B8?style=for-the-badge&labelColor=161311" alt="MIT License"></a>
</p>

---

## ⬇️ Download

Get the latest release from **[Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest)** or directly below:

| Edition | Size | Requirement | Best For | Download |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Recommended)* | ~163 MB | None (self-contained) | Most users — download and run immediately | [**Download (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.1.0/SoGs-v1.1.0-Portable.exe) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | Smaller package if .NET 8 is already installed | [**Download (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/download/v1.1.0/SoGs-v1.1.0-Lightweight.exe) |

> SoG's never connects to the internet, collects zero telemetry, and ships with zero third-party packages.

---

## 🖼️ Interface

<p align="center">
  <img src="docs/images/panel-preview.png" alt="SoG's Panel Preview" width="520">
</p>

> Left-click the tray icon or press **`Ctrl + Alt + B`** *(customizable in Settings)* from any window to toggle the panel.

---

## ✨ Features

- **Single-Card Transport Merging:** Switching between USB Cable, 2.4 GHz Dongle, and Bluetooth keeps one unified card with your custom name, pin, and alert threshold intact.
- **DualSense Bluetooth Without Steam:** Reads DualSense and DualSense Edge battery via read-only HID reports even when Steam is closed, supporting multiple controllers at once.
- **24-Hour Battery Chart & ETA:** Click any card for an interactive 24-hour battery graph with hover tooltips and transport-aware remaining time estimates.
- **Customizable Themes & Surfaces:** 8 color themes (*Olympus Gold*, *Olympus Purple*, *Ice Blue*, *Emerald*, etc.), *Windows Accent*, custom color wheel, 3 logos, Glass / Mica / Solid surfaces, and a dark Fluent tray menu.
- **Floating Edge Widget:** Optional widget that hides automatically in fullscreen games, opens in two hover stages, and snaps freely to the left or right screen edge.
- **Clean Offline & Frozen Hidden Devices:** Offline devices never show stale cached percentages; hidden devices (phones, speakers) are never polled in the background.
- **Guided Tour & 4-Step Device Report Wizard:** Interactive first-run tour plus a 30-second passive read-only HID report wizard (`Settings → General → Advanced → Report a device`) with automatic privacy sanitization.

---

## 🎧 Supported Devices

| Device | Transports | Resolution | Notes |
| :--- | :--- | :---: | :--- |
| **SteelSeries Arctis Nova 3 Wireless** | 2.4 GHz Dongle, USB Cable | **1%** | Seamless dongle ↔ wired merge; standby card while off |
| **SteelSeries Aerox 3 Wireless** | 2.4 GHz Dongle, USB Cable, Bluetooth LE | **5%** *(hardware step)* | Resilient alongside SteelSeries GG traffic |
| **Sony DualSense & DualSense Edge (PS5)** | Bluetooth, USB Cable | **10%** *(4-bit hardware)* | Works without Steam; multi-controller support |
| **Standard USB-IF HID Battery Devices** | USB / Wireless HID | **1%** *(device-dependent)* | Read-only auto-discovery with zero hardcoded VID/PID |
| **Generic Bluetooth Battery Devices** | Classic BT & BLE | **1%** *(device-dependent)* | Reads standard Windows PnP battery property |
| **Xbox Controllers** | Xbox Wireless, Bluetooth, USB | **4-level / 1%** | Smart XInput ↔ Bluetooth deduplication |

---

## 🛠️ Build From Source

Requires **.NET 8 SDK (Windows x64)**:

```powershell
# Build
dotnet build SoGs.sln

# Run all unit tests (64 tests, 0 external packages)
dotnet run --project tests\SoGs.Tests

# Publish Lightweight and Portable single-file .exe builds
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

---

<p align="center">
  <a href="CHANGELOG.md">Changelog</a> · <a href="https://github.com/MEHMETKAAN/SoGs/issues">Report Issue / Request Device</a> · <a href="LICENSE">MIT License</a>
</p>

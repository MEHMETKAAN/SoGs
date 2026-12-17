<p align="center">
  <img src="docs/images/banner.jpg" alt="SoG's" width="100%">
</p>

<h1 align="center">SoG's</h1>

<p align="center">
  Check the battery of your headset, mouse, controller, and Bluetooth devices right from the Windows 10 &amp; 11 system tray.
</p>

<p align="center">
  <a href="README.md">Türkçe</a> &nbsp;·&nbsp; <a href="README.en.md"><strong>English</strong></a>
</p>

<p align="center">
  <a href="https://github.com/MEHMETKAAN/SoGs/releases/latest"><img src="https://img.shields.io/github/v/release/MEHMETKAAN/SoGs?style=for-the-badge&label=Release&color=F5BE41&labelColor=161311" alt="Latest Release"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/releases"><img src="https://img.shields.io/github/downloads/MEHMETKAAN/SoGs/total?style=for-the-badge&label=Downloads&color=38BDF8&labelColor=161311" alt="Total Downloads"></a>
  <a href="https://github.com/MEHMETKAAN/SoGs/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/MEHMETKAAN/SoGs/ci.yml?branch=main&style=for-the-badge&label=CI&labelColor=161311" alt="CI Status"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-0078D4?style=for-the-badge&labelColor=161311" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/NuGet-0%20Packages-34D399?style=for-the-badge&labelColor=161311" alt="0 NuGet">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0-94A3B8?style=for-the-badge&labelColor=161311" alt="GPL-3.0 License"></a>
</p>

<p align="center">
  <a href="#download"><strong>Download</strong></a> &nbsp;·&nbsp;
  <a href="#features">Features</a> &nbsp;·&nbsp;
  <a href="#appearance">Appearance</a> &nbsp;·&nbsp;
  <a href="#devices">Devices</a> &nbsp;·&nbsp;
  <a href="#privacy">Privacy</a> &nbsp;·&nbsp;
  <a href="#build">Developers</a>
</p>

<br>

<p align="center">
  <img src="docs/images/en/showcase-hero.png" alt="SoG's main flyout panel, floating edge widget, and low battery notification" width="100%">
</p>

<p align="center">
  <em>Skip installing heavy vendor suites just to check battery levels.<br>SoG's stays quiet in your system tray and opens on click or with <code>Ctrl + Alt + B</code>.</em>
</p>

<br>

<a id="download"></a>
## Download

Grab the latest build from [Releases](https://github.com/MEHMETKAAN/SoGs/releases/latest) or directly below.

| Edition | Size | Requirement | Best For | Download |
| :--- | :---: | :--- | :--- | :---: |
| **Portable** *(Recommended)* | ~64 MB | None | Extract and run `SoGs.exe` directly. No installer or runtime needed. | [**Download (.zip)**](https://github.com/MEHMETKAAN/SoGs/releases/latest/download/SoGs-v1.3.2-Portable.zip) |
| **Lightweight** | ~25 MB | [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) | Smallest single executable if .NET 8 is already installed. | [**Download (.exe)**](https://github.com/MEHMETKAAN/SoGs/releases/latest/download/SoGs-v1.3.2-Lightweight.exe) |

> [!NOTE]
> **Windows SmartScreen notice:** SoG's is not code-signed yet *(SignPath Foundation open-source code signing application under review)*. If Windows shows *"Windows protected your PC"*, click **More info > Run anyway**. Every release is built from public source via GitHub Actions and ships with `SHA256SUMS` hashes.

<br>

<a id="features"></a>
## Why SoG's?

<table>
  <tr>
    <td width="50%" valign="top">
      <strong>One card per device</strong><br>
      Switching a mouse or headset between USB cable, 2.4 GHz dongle, and Bluetooth never creates duplicate cards. Custom names, pins, and battery history stay intact.
    </td>
    <td width="50%" valign="top">
      <strong>DualSense Bluetooth without Steam</strong><br>
      Reads PS5 DualSense and DualSense Edge battery via read-only HID reports even when Steam is closed, with separate cards for multiple controllers.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <strong>Stays out of fullscreen games</strong><br>
      Visual popups and the edge widget hide in fullscreen games and the shortcut never Alt-Tabs you out. Low-battery audio still plays into your headset so you know when to plug in mid-match.
    </td>
    <td width="50%" valign="top">
      <strong>Silent catalogs &amp; verified updates</strong><br>
      New devices (<code>devices.json</code>), languages (<code>locales.json</code>), and themes (<code>themes.json</code>) sync quietly without downloading a new binary. Optional background staging verifies app updates with SHA-256 and installs them on next launch.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <strong>Lean native footprint</strong><br>
      Zero third-party NuGet packages. Built strictly on .NET 8 and native Windows APIs, using around 106 MB of RAM on the self-contained build.
    </td>
    <td width="50%" valign="top">
      <strong>Clean offline &amp; hidden devices</strong><br>
      Offline devices never show stale cached percentages. Devices you hide (such as phones or speakers) are completely frozen and never polled in the background.
    </td>
  </tr>
</table>

<br>

<a id="appearance"></a>
## Appearance and customization

Choose from 8 built-in themes, follow your Windows accent color, pick any shade on the color wheel, switch between 3 logos, and pick Glass, Windows Mica, or Solid surfaces.

<p align="center">
  <img src="docs/images/en/showcase-themes.png" alt="SoG's 8 themes, 3 logos, and custom HSV color wheel" width="100%">
</p>

<br>

## 24-hour battery history and smart tracking

Click any card to inspect its 24-hour battery curve, hover over points to read exact timestamps, view remaining-time estimates, rename the device, or set a per-device low battery alert.

<p align="center">
  <img src="docs/images/en/showcase-details.png" alt="SoG's 24-hour interactive battery graph, single-card transport merging, and silent catalog sync" width="100%">
</p>

<br>

<a id="devices"></a>
## Supported devices

| Brand / Family | Transports | Notes |
| :--- | :--- | :--- |
| **SteelSeries Wireless** | 2.4 GHz Dongle, USB Cable, Bluetooth LE | Arctis Nova, Arctis, GameBuds, Aerox, Prime, and Rival lineups. Resilient alongside SteelSeries GG traffic. |
| **Logitech (HID++ 2.0)** | Bolt, Unifying, Lightspeed, Nano, G Headsets | Mice and keyboards are discovered dynamically via HID++ 2.0 without hardcoded model PIDs. |
| **Sony DualSense & Edge** | Bluetooth, USB Cable | Works without Steam; multi-controller support (10% hardware step). |
| **Standard USB-IF HID Battery** | USB / Wireless HID (`0x0006` / `0x0085`) | Auto-detects standard HID battery devices without hardcoded VID/PID entries. |
| **Generic Bluetooth** | Classic BT, Bluetooth LE | Any headset, mouse, keyboard, or phone reporting Windows Bluetooth battery (with `live` badge). |
| **Xbox Controllers** | Xbox Wireless, Bluetooth, USB Cable | Smart XInput and Bluetooth deduplication. |

<details>
<summary><strong>View all cataloged SteelSeries and Logitech models</strong></summary>

- **SteelSeries Headsets:** Arctis Nova 3 Wireless, Arctis Nova 5 Wireless, Arctis Nova 7 Wireless (all variants), Arctis Nova Pro Wireless, Arctis GameBuds, Arctis 7+, Arctis 1 Wireless, Arctis 7 Wireless.
- **SteelSeries Mice:** Aerox 3 Wireless, Aerox 5 Wireless, Aerox 9 Wireless, Prime Wireless, Prime Mini Wireless, Rival 3 Wireless, Rival 650 Wireless.
- **Logitech Receivers (HID++ 2.0):** Mice and keyboards paired to Bolt, Unifying, Lightspeed, or Nano receivers (MX Master, MX Anywhere, MX Keys, G Pro X Superlight, G502 X, G915, and more).
- **Logitech Wireless Headsets:** G733, G535, G533, G933, G935, G435, Pro X Wireless, Pro X 2 Lightspeed.

See [devices.json](devices.json) for the full, up-to-date device catalog.

</details>

<br>

## Adding a new device

If you have a proprietary 2.4 GHz wireless device that does not appear yet:

1. Open **Settings > General > Advanced > Report a device**. The wizard runs a 30-second read-only passive scan and automatically strips serial numbers, Bluetooth MAC addresses, PC name, and Windows username.
2. Open a [New Device Request](https://github.com/MEHMETKAAN/SoGs/issues/new?template=new-device.yml) and paste the report *(or use the optional email fallback inside the wizard if you do not have a GitHub account)*.
3. Our automated Device Report Bot analyzes the report and opens a tested Pull Request for `devices.json` when a known vendor protocol matches. Once merged, every installation picks up the new device silently.

<br>

<a id="privacy"></a>
## Privacy and network access

SoG's collects no telemetry, analytics, or personal data, and never contacts third-party servers. When **Settings > General > Updates** is enabled, it connects over HTTPS only to endpoints belonging to this repository:

| Endpoint | Purpose | Data Sent |
| :--- | :--- | :--- |
| `api.github.com/repos/MEHMETKAAN/SoGs/releases/latest` | Check for new releases and download `SHA256SUMS`-verified updates | App version header only (`SoGs/1.3.2`) |
| `raw.githubusercontent.com/MEHMETKAAN/SoGs/main/devices.json` | Silently sync newly added devices | None |
| `raw.githubusercontent.com/MEHMETKAAN/SoGs/main/locales.json` & `themes.json` | Silently sync community translations and color themes | None |

- **100% offline mode:** Turn off automatic updates in Settings and SoG's makes zero network requests.
- **Hardware safety:** System keyboard and mouse HID collections (`0x0001/0x0002`, `0x0001/0x0006`, `0x0001/0x0007`) are never opened. Active vendor USB queries require explicit one-time user consent.
- See [SECURITY.md](SECURITY.md) for full details and private vulnerability reporting.

<br>

<a id="build"></a>
## Build from source

Requires **.NET 8 SDK (Windows x64)**:

```powershell
# Build
dotnet build SoGs.sln -c Release

# Run all 84 unit tests (0 external packages)
dotnet run --project tests\SoGs.Tests\SoGs.Tests.csproj -c Release

# Publish Portable.zip, Lightweight.exe, and SHA256SUMS
powershell -ExecutionPolicy Bypass -File tools\publish.ps1
```

See [CONTRIBUTING.md](CONTRIBUTING.md) for contribution guidelines.

<br>

<p align="center">
  <a href="CHANGELOG.md">Changelog</a> &nbsp;·&nbsp;
  <a href="CONTRIBUTING.md">Contributing</a> &nbsp;·&nbsp;
  <a href="SECURITY.md">Security</a> &nbsp;·&nbsp;
  <a href="THIRD-PARTY-NOTICES.md">Third-Party Notices</a> &nbsp;·&nbsp;
  <a href="https://github.com/MEHMETKAAN/SoGs/issues">Report Issue / Request Device</a> &nbsp;·&nbsp;
  <a href="LICENSE">GPL-3.0 License</a>
</p>

<p align="center">
  <sub>Copyright © 2026 MEHMETKAAN · Licensed under the GNU General Public License v3.0.</sub>
</p>

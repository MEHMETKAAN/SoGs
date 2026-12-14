# Security & Privacy Policy

## Network Transparency
SoG's collects **zero telemetry, zero analytics, and zero personal data**.

When **Automatic updates** is enabled in Settings (can be disabled with one click for 100% offline operation), SoG's connects **strictly over HTTPS** to only endpoints belonging to this repository:
1. `https://api.github.com/repos/MEHMETKAAN/SoGs/releases/latest` *(and release assets hosted on `github.com` / `*.githubusercontent.com`)* — checks for new releases and verifies downloaded packages against `SHA256SUMS` before staging or replacing the executable.
2. `https://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/devices.json` — fetches validated device catalog updates (strictly limited to pre-audited protocol IDs; never downloads or executes code).
3. `https://raw.githubusercontent.com/MEHMETKAAN/SoGs/main/locales.json` & `themes.json` — fetches validated translation and color palette updates (strictly parsed as JSON data; never downloads or executes code).

## Hardware Safety
- System keyboard (`UsagePage 0x0001 / Usage 0x0006, 0x0007`) and system mouse (`UsagePage 0x0001 / Usage 0x0002`) HID collections are never opened.
- Active vendor HID queries require explicit one-time user consent (`Allow`) per USB Vendor ID and are strictly serialized through `HidGate`.
- The **Report a device** wizard performs strictly read-only passive listening and automatically strips serial numbers, Bluetooth MAC addresses, computer name, Windows username, and non-peripheral Bluetooth devices before saving any report.

## Reporting a Vulnerability
If you discover a security issue, please use GitHub's **Security → Report a vulnerability** (private security advisory) on this repository or email `sogs.app@gmail.com` without disclosing exploit details publicly.

## Reproducible Builds & Code Signing
All releases are built cleanly via GitHub Actions with `<PathMap>` enabled so no local machine paths are embedded in binaries. Every release publishes `SHA256SUMS` for independent verification.

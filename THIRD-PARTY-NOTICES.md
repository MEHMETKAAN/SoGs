# Third-Party Notices & Protocol References

SoG's ships with **zero third-party NuGet packages** and relies exclusively on the .NET 8 runtime and native Windows system APIs (`hid.dll`, `setupapi.dll`, `user32.dll`, `dwmapi.dll`, `xinput1_4.dll`, `CoreMessaging.dll`).

## Open-Source Protocol Documentation References
Protocol byte formats implemented independently in SoG's are informed by public hardware specifications and open-source community protocol documentation:

- **HeadsetControl** (GPL-3.0, protocol format reference only — no code copied) — SteelSeries Arctis & Logitech G wireless headset HID battery report formats.
- **rivalcfg** (WTFPL, protocol format reference only — no code copied) — SteelSeries Aerox, Prime, and Rival wireless mouse HID battery report formats.
- **Solaar / Logitech HID++ 2.0 Specification** — Standard Logitech HID++ 2.0 feature discovery (`0x0000`, `0x0005`, `0x1000`, `0x1001`, `0x1004`).
- **Linux Kernel `hid-playstation`** — Sony DualSense & DualSense Edge USB/Bluetooth HID battery report formats.
- **USB-IF HID Usage Tables** — Standard HID Battery Strength (`0x0006/0x0020`) and Power Device RemainingCapacity (`0x0085/0x0066`).
- **Microsoft Windows PnP / Bluetooth APIs** — `DEVPKEY_Bluetooth_Battery` and XInput battery state APIs.

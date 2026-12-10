using System.Globalization;

namespace SoGs.Core;

public static class L
{
    private static string _active = Resolve("auto");

    public static string CurrentLanguage => _active;

    public static void SetLanguage(string code) => _active = Resolve(code);

    public static string Resolve(string? code)
    {
        if (string.Equals(code, "tr", StringComparison.OrdinalIgnoreCase)) return "tr";
        if (string.Equals(code, "en", StringComparison.OrdinalIgnoreCase)) return "en";
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("tr", StringComparison.OrdinalIgnoreCase)
            ? "tr"
            : "en";
    }

    public static string T(string key)
    {
        var dict = _active == "tr" ? Tr : En;
        if (dict.TryGetValue(key, out var val)) return val;
        if (En.TryGetValue(key, out var fallback)) return fallback;
        return key;
    }

    public static string F(string key, params object[] args) => string.Format(CultureInfo.CurrentCulture, T(key), args);

    public static IReadOnlyDictionary<string, string> AllKeys(string lang) =>
        string.Equals(lang, "tr", StringComparison.OrdinalIgnoreCase) ? Tr : En;

    public static string FormatPercent(int pct) =>
        _active == "tr" ? $"%{pct}" : $"{pct}%";

    public static string FormatEta(EtaResult eta)
    {
        int totalMins = Math.Max(1, (int)Math.Round(eta.Remaining.TotalMinutes));
        string dur;
        if (totalMins >= 360)
        {
            // 6+ hours: show clean whole hours (avoid false minute-level precision like "~36 sa 18 dk").
            dur = F("eta.h", (int)Math.Round(totalMins / 60.0));
        }
        else if (totalMins >= 60)
        {
            // 1..5 hours: round to clean 5-minute steps, omit minutes if near whole hour.
            int rounded = (int)(Math.Round(totalMins / 5.0) * 5);
            int h = rounded / 60;
            int m = rounded % 60;
            dur = m >= 10 ? F("eta.hm", h, m) : F("eta.h", (int)Math.Round(rounded / 60.0));
        }
        else
        {
            dur = F("eta.m", totalMins);
        }
        return eta.IsCharging ? F("eta.toFull", dur) : F("eta.left", dur);
    }

    public static string FormatAge(TimeSpan age)
    {
        if (age.TotalMinutes < 1) return T("age.justNow");
        if (age.TotalMinutes < 60) return F("age.minsAgo", (int)age.TotalMinutes);
        if (age.TotalHours < 24) return F("age.hoursAgo", (int)age.TotalHours);
        return F("age.daysAgo", (int)age.TotalDays);
    }

    public static string ConnectionLabel(ConnectionKind c) => c switch
    {
        ConnectionKind.Dongle => T("conn.dongle"),
        ConnectionKind.Bluetooth => T("conn.bluetooth"),
        ConnectionKind.Wired => T("conn.wired"),
        _ => T("conn.unknown"),
    };

    public static string CoarseLabel(CoarseLevel level) => level switch
    {
        CoarseLevel.Empty => T("coarse.empty"),
        CoarseLevel.Low => T("coarse.low"),
        CoarseLevel.Medium => T("coarse.medium"),
        CoarseLevel.Full => T("coarse.full"),
        _ => "—",
    };

    private static readonly Dictionary<string, string> Tr = new(StringComparer.Ordinal)
    {
        ["app.name"] = "SoG's",
        ["action.refresh"] = "Yenile",
        ["action.settings"] = "Ayarlar",
        ["action.openPanel"] = "Paneli aç",
        ["action.showWidget"] = "Kenar widget'ı",
        ["action.autostart"] = "Windows ile Başlat",
        ["action.exit"] = "Çıkış",
        ["action.save"] = "Kaydet",
        ["action.hide"] = "Gizle",
        ["action.restore"] = "Göster",
        ["action.rename"] = "Yeniden adlandır",
        ["action.pin"] = "Sabitle",
        ["action.unpin"] = "Sabitlemeyi kaldır",
        ["action.copyDeviceIds"] = "Bağlı cihaz kimliklerini kopyala",
        ["action.copied"] = "Panoya kopyalandı",

        ["panel.lastReading"] = "Son güncelleme: {0}",
        ["panel.neverRead"] = "Henüz güncellenmedi",
        ["panel.emptyTitle"] = "Bağlı cihaz bulunamadı",
        ["panel.emptyBody"] = "Cihazlarını açtığında veya bağladığında burada görünecek.",
        ["panel.renamePlaceholder"] = "Özel cihaz adı...",
        ["panel.lowAlertLabel"] = "Düşük pil uyarı eşiği",
        ["panel.useGlobal"] = "Varsayılan (%{0})",
        ["panel.offlineCached"] = "Son kayıt",

        ["status.charging"] = "Şarj oluyor",
        ["status.full"] = "Tam şarj",
        ["status.low"] = "Düşük pil",
        ["status.wired"] = "Kablolu",

        ["conn.dongle"] = "Dongle",
        ["conn.bluetooth"] = "Bluetooth",
        ["conn.wired"] = "Kablo",
        ["conn.unknown"] = "Bağlı",

        ["coarse.empty"] = "Boş",
        ["coarse.low"] = "Düşük",
        ["coarse.medium"] = "Orta",
        ["coarse.full"] = "Dolu",

        ["history.title"] = "Pil Geçmişi (Son 24 saat)",
        ["history.empty"] = "Grafik için henüz yeterli veri yok.",
        ["history.yesterday"] = "Dün",

        ["eta.h"] = "~{0} sa",
        ["eta.hm"] = "~{0} sa {1} dk",
        ["eta.m"] = "~{0} dk",
        ["eta.left"] = "{0} kaldı",
        ["eta.toFull"] = "Dolmasına {0}",

        ["age.justNow"] = "az önce",
        ["age.minsAgo"] = "{0} dk önce",
        ["age.hoursAgo"] = "{0} sa önce",
        ["age.daysAgo"] = "{0} gün önce",

        ["settings.title"] = "SoG's — Ayarlar",
        ["settings.tab.appearance"] = "Görünüm",
        ["settings.tab.general"] = "Genel",

        ["appearance.themes"] = "Renk Temaları",
        ["appearance.customWheel"] = "Özel Renk Paleti",
        ["appearance.brightness"] = "Parlaklık",
        ["appearance.selectedColor"] = "Seçili renk",
        ["appearance.preview"] = "Canlı Önizleme",
        ["appearance.surface"] = "Pencere Yüzeyi",
        ["appearance.surface.glass"] = "Cam",
        ["appearance.surface.system"] = "Sistem (Mica)",
        ["appearance.surface.solid"] = "Düz",
        ["appearance.blur"] = "Arka plan bulanıklığı",
        ["appearance.opacity"] = "Cam opaklığı",
        ["appearance.logo"] = "Uygulama Logosu",
        ["appearance.logo.vector"] = "Olimpos Vektör",
        ["appearance.logo.pixel"] = "Orijinal Piksel Rozeti",
        ["appearance.logo.minimal"] = "Keskin Minimal",
        ["appearance.badgeStyle"] = "Bağlantı Etiketi",
        ["appearance.badge.pill"] = "Kapsül Etiket",
        ["appearance.badge.plain"] = "Sade Metin",
        ["appearance.colorMode"] = "Pil Çubuğu ve Halka Rengi",
        ["appearance.colorMode.theme"] = "Tek Tema Rengi",
        ["appearance.colorMode.dynamic"] = "Pil Seviyesine Göre",
        ["appearance.trayMode"] = "Sistem Tepsisi Simgesi",
        ["appearance.tray.logo"] = "Logo",
        ["appearance.tray.pct"] = "Pil Yüzdesi",
        ["appearance.tray.ring"] = "Pil Halkası",

        ["theme.olympus.name"] = "Olimpos Altını",
        ["theme.olympus.desc"] = "Sıcak altın ve kehribar",
        ["theme.amethyst.name"] = "Olimpos Moru",
        ["theme.amethyst.desc"] = "Derin ametist ışıltısı",
        ["theme.cyan.name"] = "Buz Mavisi",
        ["theme.cyan.desc"] = "Ferah buz mavisi",
        ["theme.emerald.name"] = "Zümrüt",
        ["theme.emerald.desc"] = "Canlı zümrüt yeşili",
        ["theme.solar.name"] = "Bulut Ateşi",
        ["theme.solar.desc"] = "Sıcak gün batımı tonu",
        ["theme.coral.name"] = "Kızıl Mercan",
        ["theme.coral.desc"] = "Yumuşak mercan ve gül",
        ["theme.cobalt.name"] = "Kraliyet Mavisi",
        ["theme.cobalt.desc"] = "Net elektrik mavisi",
        ["theme.amber.name"] = "Klasik Kehribar",
        ["theme.amber.desc"] = "Parlak saf kehribar",
        ["theme.windows.name"] = "Windows Rengi",
        ["theme.windows.desc"] = "Windows vurgu rengine uyar",
        ["theme.custom.name"] = "Özel Renk",
        ["theme.custom.desc"] = "Paletten seçtiğin özel renk",

        ["general.language"] = "Dil",
        ["general.lang.auto"] = "Otomatik (Windows)",
        ["general.lang.tr"] = "Türkçe",
        ["general.lang.en"] = "English",
        ["general.startup"] = "Windows açılışında otomatik başlat",
        ["general.hotkey"] = "Panel kısayolu",
        ["general.hotkeyDesc"] = "İstediğin herhangi bir pencereden SoG's panelini açıp kapatır.",
        ["general.hotkeyPrompt"] = "Tuşlara bas... (Esc: iptal)",
        ["general.hotkeyOff"] = "Kapalı",
        ["general.hotkeyClear"] = "Kaldır",
        ["general.hotkeyReset"] = "Varsayılan",
        ["general.hotkeyConflict"] = "Bu kısayol başka bir uygulama tarafından kullanılıyor.",
        ["general.hotkeyBlocked"] = "Bu kombinasyon Windows sistem kısayoluyla çakışıyor.",
        ["general.widget"] = "Kenar Widget'ı",
        ["general.widgetEnable"] = "Kenar widget'ını göster",
        ["general.widgetSide"] = "Ekran kenarı",
        ["general.side.left"] = "Sol",
        ["general.side.right"] = "Sağ",
        ["general.widgetAutoHide"] = "Kenarda otomatik gizle",
        ["general.notifications"] = "Bildirimler",
        ["general.lowThreshold"] = "Düşük pil uyarı eşiği",
        ["general.notifyPlace"] = "Bildirim konumu",
        ["general.notify.widget"] = "Widget",
        ["general.notify.windows"] = "Windows bildirimi",
        ["general.notify.off"] = "Kapalı",
        ["general.notifyFull"] = "Tam şarj (%100) bildirimi",
        ["general.notifySound"] = "Uyarı sesleri",
        ["general.refreshHardware"] = "Yenileme ve Donanım",
        ["general.usbInterval"] = "Arka planda yenileme sıklığı",
        ["general.interval.off"] = "Kapalı",
        ["general.interval.mins"] = "{0} dk",
        ["general.dsAutoWake"] = "DualSense Bluetooth pilini otomatik oku",
        ["general.dsAutoWakeDesc"] = "Steam açık değilken de pil yüzdesini okur; cihaz ayarlarına dokunmaz.",
        ["general.hiddenDevices"] = "Gizli Cihazlar",
        ["general.hiddenEmpty"] = "Gizli cihaz yok. Gizlediğin cihazlar arka planda sorgulanmaz.",
        ["general.deviceSupport"] = "Yeni Cihaz Ekleme (Çevrimdışı)",
        ["general.deviceSupportDesc"] = "Yeni bir cihaz desteği eklemek için bağlı cihazların kimlik özetini panoya kopyala. İnternete hiçbir veri gönderilmez.",

        ["notify.lowTitle"] = "Düşük pil: {0}",
        ["notify.lowBody"] = "{0} şarjı {1} seviyesine düştü",
        ["notify.fullTitle"] = "Tam şarj: {0}",
        ["notify.fullBody"] = "{0} tamamen şarj oldu (%100)",
        ["notify.connectedTitle"] = "Bağlandı: {0}",
        ["notify.connectedBody"] = "{0} · {1}",
    };

    private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        ["app.name"] = "SoG's",
        ["action.refresh"] = "Refresh",
        ["action.settings"] = "Settings",
        ["action.openPanel"] = "Open panel",
        ["action.showWidget"] = "Edge widget",
        ["action.autostart"] = "Start with Windows",
        ["action.exit"] = "Exit",
        ["action.save"] = "Save",
        ["action.hide"] = "Hide",
        ["action.restore"] = "Show",
        ["action.rename"] = "Rename",
        ["action.pin"] = "Pin",
        ["action.unpin"] = "Unpin",
        ["action.copyDeviceIds"] = "Copy connected device IDs",
        ["action.copied"] = "Copied to clipboard",

        ["panel.lastReading"] = "Last reading: {0}",
        ["panel.neverRead"] = "Not read yet",
        ["panel.emptyTitle"] = "No connected devices found",
        ["panel.emptyBody"] = "Turn on or plug in your wireless devices and they will appear here.",
        ["panel.renamePlaceholder"] = "Custom device name...",
        ["panel.lowAlertLabel"] = "Low battery alert threshold",
        ["panel.useGlobal"] = "Default ({0}%)",
        ["panel.offlineCached"] = "Last known",

        ["status.charging"] = "Charging",
        ["status.full"] = "Fully charged",
        ["status.low"] = "Low battery",
        ["status.wired"] = "Wired",

        ["conn.dongle"] = "Dongle",
        ["conn.bluetooth"] = "Bluetooth",
        ["conn.wired"] = "Cable",
        ["conn.unknown"] = "Connected",

        ["coarse.empty"] = "Empty",
        ["coarse.low"] = "Low",
        ["coarse.medium"] = "Medium",
        ["coarse.full"] = "Full",

        ["history.title"] = "Battery History (Last 24h)",
        ["history.empty"] = "Not enough readings collected yet.",
        ["history.yesterday"] = "Yesterday",

        ["eta.h"] = "~{0}h",
        ["eta.hm"] = "~{0}h {1}m",
        ["eta.m"] = "~{0}m",
        ["eta.left"] = "{0} left",
        ["eta.toFull"] = "{0} to full",

        ["age.justNow"] = "just now",
        ["age.minsAgo"] = "{0}m ago",
        ["age.hoursAgo"] = "{0}h ago",
        ["age.daysAgo"] = "{0}d ago",

        ["settings.title"] = "SoG's — Settings",
        ["settings.tab.appearance"] = "Appearance",
        ["settings.tab.general"] = "General",

        ["appearance.themes"] = "Color Themes",
        ["appearance.customWheel"] = "Custom Color Wheel",
        ["appearance.brightness"] = "Brightness",
        ["appearance.selectedColor"] = "Selected color",
        ["appearance.preview"] = "Live Preview",
        ["appearance.surface"] = "Window Surface",
        ["appearance.surface.glass"] = "Glass",
        ["appearance.surface.system"] = "System (Mica)",
        ["appearance.surface.solid"] = "Solid",
        ["appearance.blur"] = "Background blur",
        ["appearance.opacity"] = "Glass opacity",
        ["appearance.logo"] = "App Logo",
        ["appearance.logo.vector"] = "Olympus Vector",
        ["appearance.logo.pixel"] = "Original Pixel Badge",
        ["appearance.logo.minimal"] = "Sharp Minimal",
        ["appearance.badgeStyle"] = "Connection Badge",
        ["appearance.badge.pill"] = "Pill Badges",
        ["appearance.badge.plain"] = "Plain Text",
        ["appearance.colorMode"] = "Battery Bar & Ring Color",
        ["appearance.colorMode.theme"] = "Single Theme Color",
        ["appearance.colorMode.dynamic"] = "By Battery Level",
        ["appearance.trayMode"] = "System Tray Icon",
        ["appearance.tray.logo"] = "Logo",
        ["appearance.tray.pct"] = "Lowest %",
        ["appearance.tray.ring"] = "Battery Ring",

        ["theme.olympus.name"] = "Olympus Gold",
        ["theme.olympus.desc"] = "Warm gold and amber",
        ["theme.amethyst.name"] = "Olympus Purple",
        ["theme.amethyst.desc"] = "Deep amethyst radiance",
        ["theme.cyan.name"] = "Ice Blue",
        ["theme.cyan.desc"] = "Crisp frosted cyan",
        ["theme.emerald.name"] = "Emerald",
        ["theme.emerald.desc"] = "Vibrant emerald green",
        ["theme.solar.name"] = "Cloud Fire",
        ["theme.solar.desc"] = "Warm sunset orange",
        ["theme.coral.name"] = "Crimson Coral",
        ["theme.coral.desc"] = "Soft coral and rose",
        ["theme.cobalt.name"] = "Royal Blue",
        ["theme.cobalt.desc"] = "Pure electric cobalt",
        ["theme.amber.name"] = "Classic Amber",
        ["theme.amber.desc"] = "Vibrant golden amber",
        ["theme.windows.name"] = "Windows Accent",
        ["theme.windows.desc"] = "Follows Windows accent",
        ["theme.custom.name"] = "Custom Color",
        ["theme.custom.desc"] = "Your custom wheel color",

        ["general.language"] = "Language",
        ["general.lang.auto"] = "Auto (Windows)",
        ["general.lang.tr"] = "Türkçe",
        ["general.lang.en"] = "English",
        ["general.startup"] = "Start automatically with Windows",
        ["general.hotkey"] = "Panel shortcut",
        ["general.hotkeyDesc"] = "Toggle the SoG's panel from any window.",
        ["general.hotkeyPrompt"] = "Press keys... (Esc: cancel)",
        ["general.hotkeyOff"] = "Off",
        ["general.hotkeyClear"] = "Clear",
        ["general.hotkeyReset"] = "Default",
        ["general.hotkeyConflict"] = "This shortcut is already used by another app.",
        ["general.hotkeyBlocked"] = "This combination conflicts with a Windows system shortcut.",
        ["general.widget"] = "Edge Widget",
        ["general.widgetEnable"] = "Show floating edge widget",
        ["general.widgetSide"] = "Screen edge",
        ["general.side.left"] = "Left",
        ["general.side.right"] = "Right",
        ["general.widgetAutoHide"] = "Auto-hide at screen edge",
        ["general.notifications"] = "Notifications",
        ["general.lowThreshold"] = "Low battery alert threshold",
        ["general.notifyPlace"] = "Notification target",
        ["general.notify.widget"] = "Widget",
        ["general.notify.windows"] = "Windows notification",
        ["general.notify.off"] = "Off",
        ["general.notifyFull"] = "Full charge (100%) alert",
        ["general.notifySound"] = "Notification sounds",
        ["general.refreshHardware"] = "Refresh & Hardware",
        ["general.usbInterval"] = "Background device refresh",
        ["general.interval.off"] = "Off",
        ["general.interval.mins"] = "{0} min",
        ["general.dsAutoWake"] = "Auto-read DualSense Bluetooth battery",
        ["general.dsAutoWakeDesc"] = "Reads battery even when Steam is closed; never changes device settings.",
        ["general.hiddenDevices"] = "Hidden Devices",
        ["general.hiddenEmpty"] = "No hidden devices. Hidden devices stay frozen and are never polled.",
        ["general.deviceSupport"] = "Add New Device Support (Offline)",
        ["general.deviceSupportDesc"] = "Copy connected hardware IDs to clipboard to add new device support. Nothing is sent online.",

        ["notify.lowTitle"] = "Low battery: {0}",
        ["notify.lowBody"] = "{0} battery is at {1}",
        ["notify.fullTitle"] = "Fully charged: {0}",
        ["notify.fullBody"] = "{0} reached 100%",
        ["notify.connectedTitle"] = "Connected: {0}",
        ["notify.connectedBody"] = "{0} · {1}",
    };
}

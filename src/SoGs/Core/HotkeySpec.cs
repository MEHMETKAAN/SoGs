using System.Globalization;
using System.Windows.Input;

namespace SoGs.Core;

[Flags]
public enum HotkeyModifiers : uint
{
    None = 0,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,
}

/// <summary>
/// Parses, validates, and formats global Windows hotkey strings (e.g. "Ctrl+Alt+B").
/// Requires at least one modifier key so normal typing keys are never hijacked.
/// </summary>
public readonly record struct HotkeySpec(HotkeyModifiers Modifiers, uint VirtualKey, string KeyName)
{
    public const string DefaultHotkey = "Ctrl+Alt+B";

    private static readonly Dictionary<string, (uint Vk, string Display)> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = (0x20, "Space"),
        ["Tab"] = (0x09, "Tab"),
        ["Insert"] = (0x2D, "Insert"),
        ["Ins"] = (0x2D, "Insert"),
        ["Home"] = (0x24, "Home"),
        ["End"] = (0x23, "End"),
        ["PageUp"] = (0x21, "PageUp"),
        ["PgUp"] = (0x21, "PageUp"),
        ["PageDown"] = (0x22, "PageDown"),
        ["PgDn"] = (0x22, "PageDown"),
        ["Up"] = (0x26, "Up"),
        ["Down"] = (0x28, "Down"),
        ["Left"] = (0x25, "Left"),
        ["Right"] = (0x27, "Right"),
        ["NumPad0"] = (0x60, "NumPad0"),
        ["NumPad1"] = (0x61, "NumPad1"),
        ["NumPad2"] = (0x62, "NumPad2"),
        ["NumPad3"] = (0x63, "NumPad3"),
        ["NumPad4"] = (0x64, "NumPad4"),
        ["NumPad5"] = (0x65, "NumPad5"),
        ["NumPad6"] = (0x66, "NumPad6"),
        ["NumPad7"] = (0x67, "NumPad7"),
        ["NumPad8"] = (0x68, "NumPad8"),
        ["NumPad9"] = (0x69, "NumPad9"),
    };

    public string CanonicalText => Format(Modifiers, KeyName);

    public string DisplayText => CanonicalText.Replace("+", " + ");

    public static bool IsBlockedCombo(HotkeyModifiers mods, uint vk)
    {
        // Block Windows GPU driver reset (Win+Ctrl+Shift+B), Alt+F4, and Ctrl+Alt+Delete.
        if (vk == (uint)'B' && mods == (HotkeyModifiers.Win | HotkeyModifiers.Control | HotkeyModifiers.Shift))
            return true;
        if (vk == 0x73 /* F4 */ && mods == HotkeyModifiers.Alt)
            return true;
        if (vk == 0x2E /* Delete */ && mods == (HotkeyModifiers.Control | HotkeyModifiers.Alt))
            return true;
        return false;
    }

    public static bool TryParse(string? text, out HotkeySpec spec)
    {
        spec = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return false;

        HotkeyModifiers mods = HotkeyModifiers.None;
        uint vk = 0;
        string? keyName = null;

        foreach (string raw in parts)
        {
            if (raw.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || raw.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                mods |= HotkeyModifiers.Control;
                continue;
            }
            if (raw.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                mods |= HotkeyModifiers.Alt;
                continue;
            }
            if (raw.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                mods |= HotkeyModifiers.Shift;
                continue;
            }
            if (raw.Equals("Win", StringComparison.OrdinalIgnoreCase) || raw.Equals("Windows", StringComparison.OrdinalIgnoreCase))
            {
                mods |= HotkeyModifiers.Win;
                continue;
            }

            if (keyName is not null) return false; // More than one primary key
            if (!TryParseKeyToken(raw, out vk, out keyName)) return false;
        }

        if (mods == HotkeyModifiers.None || vk == 0 || string.IsNullOrEmpty(keyName))
            return false;
        if (IsBlockedCombo(mods, vk))
            return false;

        spec = new HotkeySpec(mods, vk, keyName);
        return true;
    }

    public static bool TryFromWpfKey(ModifierKeys wpfMods, Key key, bool winPressed, out HotkeySpec spec)
    {
        spec = default;

        // Ignore standalone modifier presses.
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.None)
            return false;

        HotkeyModifiers mods = HotkeyModifiers.None;
        if ((wpfMods & ModifierKeys.Control) != 0) mods |= HotkeyModifiers.Control;
        if ((wpfMods & ModifierKeys.Alt) != 0) mods |= HotkeyModifiers.Alt;
        if ((wpfMods & ModifierKeys.Shift) != 0) mods |= HotkeyModifiers.Shift;
        if ((wpfMods & ModifierKeys.Windows) != 0 || winPressed) mods |= HotkeyModifiers.Win;

        if (mods == HotkeyModifiers.None) return false;

        if (!TryMapWpfKey(key, out uint vk, out string keyName)) return false;
        if (IsBlockedCombo(mods, vk)) return false;

        spec = new HotkeySpec(mods, vk, keyName);
        return true;
    }

    public static string Sanitize(string? text)
    {
        if (text is null) return DefaultHotkey;
        if (string.IsNullOrWhiteSpace(text)) return "";
        return TryParse(text, out var spec) ? spec.CanonicalText : DefaultHotkey;
    }

    private static string Format(HotkeyModifiers mods, string keyName)
    {
        var parts = new List<string>(5);
        if ((mods & HotkeyModifiers.Win) != 0) parts.Add("Win");
        if ((mods & HotkeyModifiers.Control) != 0) parts.Add("Ctrl");
        if ((mods & HotkeyModifiers.Alt) != 0) parts.Add("Alt");
        if ((mods & HotkeyModifiers.Shift) != 0) parts.Add("Shift");
        parts.Add(keyName);
        return string.Join("+", parts);
    }

    private static bool TryParseKeyToken(string token, out uint vk, out string display)
    {
        vk = 0;
        display = "";

        if (token.Length == 1)
        {
            char c = char.ToUpperInvariant(token[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = c;
                display = c.ToString();
                return true;
            }
            return false;
        }

        if (token.Length is 2 or 3 && (token[0] == 'F' || token[0] == 'f')
            && int.TryParse(token[1..], NumberStyles.None, CultureInfo.InvariantCulture, out int fNum) && fNum is >= 1 and <= 12)
        {
            vk = (uint)(0x70 + (fNum - 1));
            display = $"F{fNum}";
            return true;
        }

        if (NamedKeys.TryGetValue(token, out var named))
        {
            vk = named.Vk;
            display = named.Display;
            return true;
        }

        return false;
    }

    private static bool TryMapWpfKey(Key key, out uint vk, out string display)
    {
        vk = 0;
        display = "";

        if (key is >= Key.A and <= Key.Z)
        {
            char c = (char)('A' + (key - Key.A));
            vk = c;
            display = c.ToString();
            return true;
        }
        if (key is >= Key.D0 and <= Key.D9)
        {
            char c = (char)('0' + (key - Key.D0));
            vk = c;
            display = c.ToString();
            return true;
        }
        if (key is >= Key.NumPad0 and <= Key.NumPad9)
        {
            int n = key - Key.NumPad0;
            vk = (uint)(0x60 + n);
            display = $"NumPad{n}";
            return true;
        }
        if (key is >= Key.F1 and <= Key.F12)
        {
            int n = 1 + (key - Key.F1);
            vk = (uint)(0x70 + (n - 1));
            display = $"F{n}";
            return true;
        }

        return key switch
        {
            Key.Space => Assign(0x20, "Space", out vk, out display),
            Key.Tab => Assign(0x09, "Tab", out vk, out display),
            Key.Insert => Assign(0x2D, "Insert", out vk, out display),
            Key.Home => Assign(0x24, "Home", out vk, out display),
            Key.End => Assign(0x23, "End", out vk, out display),
            Key.PageUp => Assign(0x21, "PageUp", out vk, out display),
            Key.PageDown => Assign(0x22, "PageDown", out vk, out display),
            Key.Up => Assign(0x26, "Up", out vk, out display),
            Key.Down => Assign(0x28, "Down", out vk, out display),
            Key.Left => Assign(0x25, "Left", out vk, out display),
            Key.Right => Assign(0x27, "Right", out vk, out display),
            _ => false,
        };
    }

    private static bool Assign(uint code, string name, out uint vk, out string display)
    {
        vk = code;
        display = name;
        return true;
    }
}

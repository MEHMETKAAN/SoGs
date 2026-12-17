using System.Runtime.InteropServices;
using System.Windows.Interop;
using SoGs.Core;

namespace SoGs.Interop;

/// <summary>
/// Registers a single system-wide Win32 global hotkey (RegisterHotKey) on a hidden message-only window.
/// </summary>
public sealed class GlobalHotkey : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0x5347; // "SG"
    private const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _source;
    private bool _registered;
    private bool _disposed;

    public string ActiveHotkey { get; private set; } = "";
    public event Action? Pressed;

    public GlobalHotkey()
    {
        _source = new HwndSource(new HwndSourceParameters("SoGsHotkeySink")
        {
            WindowStyle = 0,
            ExtendedWindowStyle = 0x08000080,
            Width = 0,
            Height = 0,
        });
        _source.AddHook(WndProc);
    }

    public bool Apply(string? hotkeyText)
    {
        if (_disposed) return false;
        if (string.IsNullOrWhiteSpace(hotkeyText))
        {
            Unregister();
            ActiveHotkey = "";
            return true;
        }

        if (!HotkeySpec.TryParse(hotkeyText, out var spec))
            return false;

        Unregister();

        bool ok = RegisterHotKey(_source.Handle, HotkeyId, (uint)spec.Modifiers | MOD_NOREPEAT, spec.VirtualKey);
        if (ok)
        {
            _registered = true;
            ActiveHotkey = spec.CanonicalText;
            return true;
        }

        Log.Write($"GlobalHotkey: RegisterHotKey failed for '{spec.CanonicalText}' (err {Marshal.GetLastWin32Error()}).");
        ActiveHotkey = "";
        return false;
    }

    public void Unregister()
    {
        if (_registered && !_disposed)
        {
            try { UnregisterHotKey(_source.Handle, HotkeyId); } catch { }
            _registered = false;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam == (IntPtr)HotkeyId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        Unregister();
        _disposed = true;
        try { _source.RemoveHook(WndProc); } catch { }
        try { _source.Dispose(); } catch { }
    }
}

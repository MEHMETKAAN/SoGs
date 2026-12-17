using System.Runtime.InteropServices;
using System.Windows.Interop;
using SoGs.Core;
using SoGs.Interop;

namespace SoGs.Ui;

/// <summary>
/// Listens for real-time Windows hardware arrival/removal and Bluetooth PnP changes via a hidden
/// WS_POPUP top-level window registered with RegisterDeviceNotification for HID &amp; USB interfaces.
/// Never writes to any device.
/// </summary>
internal sealed class DeviceWatcher : IDisposable
{
    private const int WM_DEVICECHANGE = 0x0219;
    private const int DBT_DEVNODES_CHANGED = 0x0007;
    private const int DBT_DEVICEARRIVAL = 0x8000;
    private const int DBT_DEVICEREMOVECOMPLETE = 0x8004;
    private const int DBT_DEVTYP_DEVICEINTERFACE = 5;
    private const int DEVICE_NOTIFY_WINDOW_HANDLE = 0;
    private const int WS_POPUP = unchecked((int)0x80000000);

    private static readonly Guid GuidDevinterfaceUsbDevice = new("A5DCBF10-6530-11D2-901F-00C04FB951ED");

    [StructLayout(LayoutKind.Sequential)]
    private struct DevBroadcastDeviceInterface
    {
        public int Size;
        public int DeviceType;
        public int Reserved;
        public Guid ClassGuid;
        public short Name;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterDeviceNotification(
        IntPtr recipient,
        ref DevBroadcastDeviceInterface notificationFilter,
        int flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterDeviceNotification(IntPtr handle);

    private readonly HwndSource _window;
    private readonly IntPtr _hidReg;
    private readonly IntPtr _usbReg;
    private bool _disposed;

    /// <summary>Fired when a HID or USB device interface arrives (true) or is removed (false).</summary>
    public event Action<bool>? HidOrUsbChanged;

    /// <summary>Fired when Windows broadcasts DBT_DEVNODES_CHANGED (e.g. Bluetooth connect/disconnect).</summary>
    public event Action? DeviceTreeChanged;

    public DeviceWatcher()
    {
        // Must be a top-level WS_POPUP window so Windows delivers DBT_DEVNODES_CHANGED broadcasts reliably;
        // WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE keeps it invisible to Alt+Tab and taskbar enumerators.
        _window = new HwndSource(new HwndSourceParameters("SoGsDeviceWatch")
        {
            WindowStyle = WS_POPUP,
            ExtendedWindowStyle = 0x08000080,
            Width = 0,
            Height = 0,
        });
        _window.AddHook(WndProc);

        HidNative.HidD_GetHidGuid(out Guid hidGuid);
        _hidReg = RegisterInterface(hidGuid);
        _usbReg = RegisterInterface(GuidDevinterfaceUsbDevice);
    }

    private IntPtr RegisterInterface(Guid classGuid)
    {
        var filter = new DevBroadcastDeviceInterface
        {
            Size = Marshal.SizeOf<DevBroadcastDeviceInterface>(),
            DeviceType = DBT_DEVTYP_DEVICEINTERFACE,
            ClassGuid = classGuid,
        };
        IntPtr handle = RegisterDeviceNotification(_window.Handle, ref filter, DEVICE_NOTIFY_WINDOW_HANDLE);
        if (handle == IntPtr.Zero)
            Log.Write($"DeviceWatcher: RegisterDeviceNotification({classGuid}) failed ({Marshal.GetLastWin32Error()}).");
        return handle;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_DEVICECHANGE) return IntPtr.Zero;
        try
        {
            int evt = wParam.ToInt32();
            if (evt == DBT_DEVICEARRIVAL || evt == DBT_DEVICEREMOVECOMPLETE)
            {
                HidOrUsbChanged?.Invoke(evt == DBT_DEVICEARRIVAL);
            }
            else if (evt == DBT_DEVNODES_CHANGED)
            {
                DeviceTreeChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Log.Error("DeviceWatcher.WndProc", ex);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_hidReg != IntPtr.Zero) UnregisterDeviceNotification(_hidReg);
        if (_usbReg != IntPtr.Zero) UnregisterDeviceNotification(_usbReg);
        _window.Dispose();
    }
}

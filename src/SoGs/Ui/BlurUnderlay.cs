using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using SoGs.Core;
using Windows.UI.Composition;

namespace SoGs.Ui;

/// <summary>
/// Renders a smooth anti-aliased rounded HostBackdropBrush blur underlay
/// behind a translucent WPF window using Windows.UI.Composition (zero NuGet deps).
/// </summary>
internal sealed class BlurUnderlay : IDisposable
{
    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICompositorDesktopInterop
    {
        void CreateDesktopWindowTarget(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IntPtr target);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions { public int Size, ThreadType, ApartmentType; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr controller);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    private const int WM_WINDOWPOSCHANGED = 0x0047, WM_NCHITTEST = 0x0084, WM_MOUSEACTIVATE = 0x0021;
    private const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40, SWP_HIDEWINDOW = 0x80, SWP_NOOWNERZORDER = 0x200;

    private static IntPtr _queue;
    private static Compositor? _compositor;

    private readonly Window _owner;
    private readonly IntPtr _ownerHwnd;
    private readonly HwndSource _host;
    private readonly CompositionTarget _target;
    private readonly ContainerVisual _root;
    private readonly CompositionBrush _brush;
    private readonly SpriteVisual _visual;
    private readonly CompositionRoundedRectangleGeometry _geom;
    private readonly CompositionGeometricClip _clip;
    private float _radius = 14f;
    private float _opacity;
    private bool _disposed;

    public static BlurUnderlay? Attach(Window owner)
    {
        try { return new BlurUnderlay(owner); }
        catch (Exception ex)
        {
            Log.Error("BlurUnderlay.Attach", ex);
            return null;
        }
    }

    private BlurUnderlay(Window owner)
    {
        _owner = owner;
        _ownerHwnd = new WindowInteropHelper(owner).EnsureHandle();

        if (_compositor is null)
        {
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(
                new DispatcherQueueOptions { Size = Marshal.SizeOf<DispatcherQueueOptions>(), ThreadType = 2, ApartmentType = 2 },
                out _queue));
            _compositor = new Compositor();
        }

        // Only apply WS_EX_TOPMOST (0x8) when owner itself is Topmost so non-topmost SettingsWindow stays in normal z-order.
        int exStyle = 0x00200000 | 0x08000000 | 0x80 | 0x20 | (owner.Topmost ? 0x8 : 0);
        _host = new HwndSource(new HwndSourceParameters("SoGsBlurUnderlay")
        {
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = exStyle,
            Width = 1,
            Height = 1,
        });
        _host.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) =>
        {
            if (msg == WM_NCHITTEST) { handled = true; return new IntPtr(-1); }
            if (msg == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(3); }
            return IntPtr.Zero;
        });

        int on = 1;
        DwmSetWindowAttribute(_host.Handle, 17, ref on, sizeof(int));

        IntPtr unknown = ((WinRT.IWinRTObject)_compositor).NativeObject.ThisPtr;
        var interop = (ICompositorDesktopInterop)Marshal.GetObjectForIUnknown(unknown);
        interop.CreateDesktopWindowTarget(_host.Handle, owner.Topmost, out IntPtr raw);
        try { _target = Windows.UI.Composition.Desktop.DesktopWindowTarget.FromAbi(raw); }
        finally { Marshal.Release(raw); }

        _root = _compositor.CreateContainerVisual();
        _brush = _compositor.CreateHostBackdropBrush();
        _visual = _compositor.CreateSpriteVisual();
        _visual.Brush = _brush;
        _geom = _compositor.CreateRoundedRectangleGeometry();
        _clip = _compositor.CreateGeometricClip(_geom);
        _visual.Clip = _clip;
        _root.Children.InsertAtTop(_visual);
        _target.Root = _root;

        HwndSource.FromHwnd(_ownerHwnd)?.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool _) =>
        {
            if (msg == WM_WINDOWPOSCHANGED) Sync();
            return IntPtr.Zero;
        });
        owner.IsVisibleChanged += (_, _) => Sync();
        owner.Closed += (_, _) => Dispose();
    }

    public void Update(double cornerRadiusPx, double opacity)
    {
        if (_disposed) return;
        _radius = (float)Math.Max(0, cornerRadiusPx);
        _opacity = (float)Math.Clamp(opacity, 0, 1);
        Sync();
    }

    public void Sync()
    {
        if (_disposed || _compositor is null) return;
        bool visible = _opacity > 0.01f && IsWindowVisible(_ownerHwnd) && !IsIconic(_ownerHwnd);
        if (!visible || !GetWindowRect(_ownerHwnd, out var rect))
        {
            SetWindowPos(_host.Handle, _ownerHwnd, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_HIDEWINDOW | SWP_NOOWNERZORDER);
            return;
        }

        int w = Math.Max(1, rect.Right - rect.Left);
        int h = Math.Max(1, rect.Bottom - rect.Top);
        SetWindowPos(_host.Handle, _ownerHwnd, rect.Left, rect.Top, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW | SWP_NOOWNERZORDER);

        _visual.Size = new Vector2(w, h);
        _visual.Opacity = _opacity;
        _geom.Size = new Vector2(w, h);
        _geom.CornerRadius = new Vector2(_radius, _radius);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _clip.Dispose(); } catch { }
        try { _geom.Dispose(); } catch { }
        try { _visual.Dispose(); } catch { }
        try { _target.Dispose(); } catch { }
        try { _brush.Dispose(); } catch { }
        try { _root.Dispose(); } catch { }
        try { _host.Dispose(); } catch { }
    }
}

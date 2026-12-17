using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using SoGs.Core;
using Windows.UI.Composition;

namespace SoGs.Ui;

/// <summary>
/// Renders a smooth anti-aliased rounded HostBackdropBrush frosted blur underlay
/// plus a smoked luminosity veil (matching Windows 11 Acrylic depth) behind translucent WPF windows,
/// with synchronized Composition slide/fade animations so blur moves in lockstep with WPF content.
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
    private readonly HwndSource? _ownerSource;
    private readonly HwndSourceHook _ownerHook;
    private readonly HwndSource _host;
    private readonly CompositionTarget _target;
    private readonly ContainerVisual _root;
    private readonly CompositionBrush _backdropBrush;
    private readonly CompositionColorBrush _veilBrush;
    private readonly SpriteVisual _backdropVisual;
    private readonly SpriteVisual _veilVisual;
    private readonly CompositionRoundedRectangleGeometry _geom;
    private readonly CompositionGeometricClip _clip;
    private float _radius = 14f;
    private float _opacity;
    private bool _animating;
    private int _animGen;
    private bool _disposed;

    /// <summary>
    /// DWMWA_USE_HOSTBACKDROPBRUSH (17) + Desktop HostBackdropBrush requires Windows 11 (build 22000+).
    /// On Windows 10 it returns E_INVALIDARG and renders an opaque black rectangle if attached anyway.
    /// </summary>
    public static bool IsHostBackdropSupported => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    public static BlurUnderlay? Attach(Window owner)
    {
        if (!IsHostBackdropSupported) return null;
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
            if (_queue == IntPtr.Zero)
            {
                Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(
                    new DispatcherQueueOptions { Size = Marshal.SizeOf<DispatcherQueueOptions>(), ThreadType = 2, ApartmentType = 2 },
                    out _queue));
            }
            _compositor = new Compositor();
        }

        int exStyle = 0x00200000 | 0x08000000 | 0x80 | 0x20 | (owner.Topmost ? 0x8 : 0);
        _host = new HwndSource(new HwndSourceParameters("SoGsBlurUnderlay")
        {
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = exStyle,
            Width = 1,
            Height = 1,
        });

        try
        {
            _host.AddHook((IntPtr _, int msg, IntPtr _, IntPtr _, ref bool handled) =>
            {
                if (msg == WM_NCHITTEST) { handled = true; return new IntPtr(-1); }
                if (msg == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(3); }
                return IntPtr.Zero;
            });

            int on = 1;
            int hr = DwmSetWindowAttribute(_host.Handle, 17, ref on, sizeof(int));
            if (hr != 0)
                throw new COMException($"DWMWA_USE_HOSTBACKDROPBRUSH failed (0x{hr:X8}).", hr);

            IntPtr unknown = ((WinRT.IWinRTObject)_compositor).NativeObject.ThisPtr;
            var interop = (ICompositorDesktopInterop)Marshal.GetObjectForIUnknown(unknown);
            // isTopmost=true places the Composition target on top of the host HWND's own visual surface
            // (independent of WS_EX_TOPMOST); passing false prevents blur from rendering on non-topmost modals like Settings.
            interop.CreateDesktopWindowTarget(_host.Handle, true, out IntPtr raw);
            try { _target = Windows.UI.Composition.Desktop.DesktopWindowTarget.FromAbi(raw); }
            finally { Marshal.Release(raw); }

            _root = _compositor.CreateContainerVisual();
            _geom = _compositor.CreateRoundedRectangleGeometry();
            _clip = _compositor.CreateGeometricClip(_geom);
            _root.Clip = _clip;

            // Layer 1: real-time frosted desktop backdrop blur
            _backdropBrush = _compositor.CreateHostBackdropBrush();
            _backdropVisual = _compositor.CreateSpriteVisual();
            _backdropVisual.Brush = _backdropBrush;

            // Layer 2: smoked dark obsidian luminosity veil (keeps bright wallpapers rich & velvety, never milky white)
            _veilBrush = _compositor.CreateColorBrush(ResolveVeilColor(ThemeEngine.IsDark));
            _veilVisual = _compositor.CreateSpriteVisual();
            _veilVisual.Brush = _veilBrush;

            _root.Children.InsertAtBottom(_backdropVisual);
            _root.Children.InsertAtTop(_veilVisual);
            _target.Root = _root;

            _ownerHook = (IntPtr _, int msg, IntPtr _, IntPtr _, ref bool _) =>
            {
                if (msg == WM_WINDOWPOSCHANGED) Sync();
                return IntPtr.Zero;
            };
            _ownerSource = HwndSource.FromHwnd(_ownerHwnd);
            _ownerSource?.AddHook(_ownerHook);
            owner.IsVisibleChanged += OnOwnerVisibleChanged;
            owner.Closed += OnOwnerClosed;
        }
        catch
        {
            try { _host.Dispose(); } catch { }
            throw;
        }
    }

    private void OnOwnerVisibleChanged(object sender, DependencyPropertyChangedEventArgs e) => Sync();
    private void OnOwnerClosed(object? sender, EventArgs e) => Dispose();

    private static Windows.UI.Color ResolveVeilColor(bool dark) =>
        dark
            ? Windows.UI.Color.FromArgb(148, 9, 9, 12)
            : Windows.UI.Color.FromArgb(24, 248, 248, 252);

    public void Update(double cornerRadiusPx, double opacity)
    {
        if (_disposed) return;
        _radius = (float)Math.Max(0, cornerRadiusPx);
        _opacity = (float)Math.Clamp(opacity, 0, 1);
        _veilBrush.Color = ResolveVeilColor(ThemeEngine.IsDark);
        _animGen++;
        _animating = false;
        _root.StopAnimation("Opacity");
        _root.StopAnimation("Offset");
        _root.Offset = Vector3.Zero;
        Sync();
    }

    /// <summary>
    /// Animates the frosted blur underlay IN in exact lockstep with the WPF window's slide + fade entrance.
    /// </summary>
    public void AnimateIn(double cornerRadiusPx, double fromOffsetXPx, double fromOffsetYPx, int durationMs)
    {
        if (_disposed || _compositor is null) return;
        _radius = (float)Math.Max(0, cornerRadiusPx);
        _opacity = 1.0f;
        _veilBrush.Color = ResolveVeilColor(ThemeEngine.IsDark);
        int gen = ++_animGen;
        _animating = true;

        // Pre-seed starting opacity & offset BEFORE Sync shows the host HWND so there is zero 1-frame opaque flash.
        _root.StopAnimation("Opacity");
        _root.StopAnimation("Offset");
        _root.Opacity = 0f;
        _root.Offset = new Vector3((float)fromOffsetXPx, (float)fromOffsetYPx, 0f);
        Sync();

        var ease = _compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1.0f), new Vector2(0.30f, 1.0f));
        var batch = _compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

        var opAnim = _compositor.CreateScalarKeyFrameAnimation();
        opAnim.InsertKeyFrame(0.0f, 0.0f);
        opAnim.InsertKeyFrame(1.0f, 1.0f, ease);
        opAnim.Duration = TimeSpan.FromMilliseconds(Math.Max(60, durationMs));

        var offAnim = _compositor.CreateVector3KeyFrameAnimation();
        offAnim.InsertKeyFrame(0.0f, new Vector3((float)fromOffsetXPx, (float)fromOffsetYPx, 0f));
        offAnim.InsertKeyFrame(1.0f, Vector3.Zero, ease);
        offAnim.Duration = TimeSpan.FromMilliseconds(Math.Max(60, durationMs));

        _root.StartAnimation("Opacity", opAnim);
        _root.StartAnimation("Offset", offAnim);

        batch.Completed += (_, _) =>
        {
            if (!_disposed && _animGen == gen)
                _animating = false;
            try { batch.Dispose(); } catch { }
        };
        batch.End();
    }

    /// <summary>
    /// Animates the frosted blur underlay OUT in exact lockstep with the WPF window's slide + fade exit.
    /// </summary>
    public void AnimateOut(double toOffsetXPx, double toOffsetYPx, int durationMs)
    {
        if (_disposed || _compositor is null || _opacity <= 0.01f) return;
        int gen = ++_animGen;
        _animating = true;

        var ease = _compositor.CreateCubicBezierEasingFunction(new Vector2(0.22f, 1.0f), new Vector2(0.36f, 1.0f));
        var batch = _compositor.CreateScopedBatch(CompositionBatchTypes.Animation);

        var opAnim = _compositor.CreateScalarKeyFrameAnimation();
        opAnim.InsertKeyFrame(1.0f, 0.0f, ease);
        opAnim.Duration = TimeSpan.FromMilliseconds(Math.Max(50, durationMs));

        var offAnim = _compositor.CreateVector3KeyFrameAnimation();
        offAnim.InsertKeyFrame(1.0f, new Vector3((float)toOffsetXPx, (float)toOffsetYPx, 0f), ease);
        offAnim.Duration = TimeSpan.FromMilliseconds(Math.Max(50, durationMs));

        _root.StartAnimation("Opacity", opAnim);
        _root.StartAnimation("Offset", offAnim);

        batch.Completed += (_, _) =>
        {
            if (!_disposed && _animGen == gen)
                _animating = false;
            try { batch.Dispose(); } catch { }
        };
        batch.End();
    }

    public void HideImmediate()
    {
        if (_disposed) return;
        _animGen++;
        _animating = false;
        _opacity = 0f;
        _root.StopAnimation("Opacity");
        _root.StopAnimation("Offset");
        _root.Opacity = 0f;
        _root.Offset = Vector3.Zero;
        SetWindowPos(_host.Handle, _ownerHwnd, 0, 0, 0, 0, SWP_NOACTIVATE | SWP_HIDEWINDOW | SWP_NOOWNERZORDER);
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

        var size = new Vector2(w, h);
        _root.Size = size;
        if (!_animating)
            _root.Opacity = _opacity;
        _backdropVisual.Size = size;
        _veilVisual.Size = size;
        _geom.Size = size;
        _geom.CornerRadius = new Vector2(_radius, _radius);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _owner.IsVisibleChanged -= OnOwnerVisibleChanged; } catch { }
        try { _owner.Closed -= OnOwnerClosed; } catch { }
        try { _ownerSource?.RemoveHook(_ownerHook); } catch { }
        try { _clip.Dispose(); } catch { }
        try { _geom.Dispose(); } catch { }
        try { _veilVisual.Dispose(); } catch { }
        try { _backdropVisual.Dispose(); } catch { }
        try { _veilBrush.Dispose(); } catch { }
        try { _backdropBrush.Dispose(); } catch { }
        try { _target.Dispose(); } catch { }
        try { _root.Dispose(); } catch { }
        try { _host.Dispose(); } catch { }
    }
}

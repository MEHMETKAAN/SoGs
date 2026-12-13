using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using SoGs.Core;

namespace SoGs.Ui;

public static class DeviceIcons
{
    public static string DevicePathData(DeviceKind kind) => kind switch
    {
        // Refined SoG's headset: clean arched band, tapered cushioned earcups, subtle boom mic hint.
        DeviceKind.Headset =>
            "M4,14.5 L4,12 A8,8 0 0,1 20,12 L20,14.5 " +
            "M4,13.5 L6.2,13.5 C7.2,13.5 8,14.3 8,15.3 L8,18.2 C8,19.2 7.2,20 6.2,20 L5.4,20 C4.1,20 3.2,19 3.2,17.8 L3.2,14.8 C3.2,14.1 3.5,13.5 4,13.5 Z " +
            "M20,13.5 L17.8,13.5 C16.8,13.5 16,14.3 16,15.3 L16,18.2 C16,19.2 16.8,20 17.8,20 L18.6,20 C19.9,20 20.8,19 20.8,17.8 L20.8,14.8 C20.8,14.1 20.5,13.5 20,13.5 Z " +
            "M18.2,20 C17.6,21.5 16.1,22.2 13.8,22.2",

        // Sleek sculpted gaming mouse silhouette with split top seam and crisp scroll wheel capsule.
        DeviceKind.Mouse =>
            "M12,2.8 C8.4,2.8 6,5.5 6,9.2 L6,14.6 C6,18.5 8.6,21.2 12,21.2 C15.4,21.2 18,18.5 18,14.6 L18,9.2 C18,5.5 15.6,2.8 12,2.8 Z " +
            "M12,2.8 L12,6.2 M12,6.6 L12,10.2 M6.2,10.4 C9.6,11.1 14.4,11.1 17.8,10.4",

        // Ergonomic wireless gamepad with crisp handles, d-pad cross, and diamond action dots.
        DeviceKind.Controller =>
            "M7.4,6.2 L16.6,6.2 C19.3,6.2 21.3,8.3 21.6,11.2 L22.1,16.1 C22.3,17.9 20.9,19.3 19.2,19.1 C17.9,18.9 17.1,18.0 16.2,16.7 L15.2,15.2 L8.8,15.2 L7.8,16.7 C6.9,18.0 6.1,18.9 4.8,19.1 C3.1,19.3 1.7,17.9 1.9,16.1 L2.4,11.2 C2.7,8.3 4.7,6.2 7.4,6.2 Z " +
            "M6.0,10.8 L9.6,10.8 M7.8,9.0 L7.8,12.6 " +
            "M15.4,10.2 A0.55,0.55 0 1,0 15.4,10.21 M17.6,11.8 A0.55,0.55 0 1,0 17.6,11.81 M17.6,9.2 A0.55,0.55 0 1,0 17.6,9.21",

        // Clean low-profile mechanical keyboard frame with subtle keycap clusters & spacebar.
        DeviceKind.Keyboard =>
            "M3.4,5.8 L20.6,5.8 C21.5,5.8 22.2,6.5 22.2,7.4 L22.2,16.6 C22.2,17.5 21.5,18.2 20.6,18.2 L3.4,18.2 C2.5,18.2 1.8,17.5 1.8,16.6 L1.8,7.4 C1.8,6.5 2.5,5.8 3.4,5.8 Z " +
            "M5.4,9.4 L6.8,9.4 M9.6,9.4 L11.0,9.4 M13.8,9.4 L15.2,9.4 M18.0,9.4 L18.8,9.4 " +
            "M5.4,12.3 L7.4,12.3 M10.2,12.3 L13.8,12.3 M16.6,12.3 L18.8,12.3 " +
            "M7.4,15.2 L16.6,15.2",

        // Sleek smartphone silhouette with earpiece speaker and bottom home indicator bar.
        DeviceKind.Phone =>
            "M7.4,2.8 L16.6,2.8 C17.7,2.8 18.5,3.6 18.5,4.7 L18.5,19.3 C18.5,20.4 17.7,21.2 16.6,21.2 L7.4,21.2 C6.3,21.2 5.5,20.4 5.5,19.3 L5.5,4.7 C5.5,3.6 6.3,2.8 7.4,2.8 Z " +
            "M10.4,5.4 L13.6,5.4 M10.6,18.4 L13.4,18.4",

        // Clean rounded wireless battery cell for generic Bluetooth/unknown devices.
        _ =>
            "M4.5,7.2 L18.5,7.2 C19.6,7.2 20.5,8.1 20.5,9.2 L20.5,14.8 C20.5,15.9 19.6,16.8 18.5,16.8 L4.5,16.8 C3.4,16.8 2.5,15.9 2.5,14.8 L2.5,9.2 C2.5,8.1 3.4,7.2 4.5,7.2 Z " +
            "M22.2,10.2 L22.2,13.8 M7.2,10.2 L7.2,13.8 M11.2,10.2 L11.2,13.8",
    };

    public static string ConnectionPathData(ConnectionKind conn) => conn switch
    {
        ConnectionKind.Bluetooth => "M7,6.5 L17,17 L12,22 L12,2 L17,7 L7,17.5",
        ConnectionKind.Wired => "M13.2,2.2 L4.5,13.6 L11.6,13.6 L10.8,21.8 L19.5,10.4 L12.4,10.4 Z",
        ConnectionKind.Dongle => "M7,4.2 L17,4.2 C18.1,4.2 19,5.1 19,6.2 L19,17.8 C19,18.9 18.1,19.8 17,19.8 L7,19.8 C5.9,19.8 5,18.9 5,17.8 L5,6.2 C5,5.1 5.9,4.2 7,4.2 Z M9.5,9 L14.5,9 M12,9 L12,14.5",
        _ => "M12,12 m-5,0 a5,5 0 1,0 10,0 a5,5 0 1,0 -10,0",
    };

    public static System.Windows.Shapes.Path CreateDeviceIcon(DeviceKind kind, double size, Brush stroke) => new()
    {
        Data = Geometry.Parse(DevicePathData(kind)),
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        Stroke = stroke,
        StrokeThickness = 1.65,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
    };

    public static System.Windows.Shapes.Path CreateConnectionIcon(ConnectionKind conn, double size, Brush stroke) => new()
    {
        Data = Geometry.Parse(ConnectionPathData(conn)),
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        Stroke = stroke,
        StrokeThickness = 1.85,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
    };

    /// <summary>
    /// Filled luminous lightning bolt glyph used next to the "Charging" status label.
    /// </summary>
    public static System.Windows.Shapes.Path CreateChargingBoltIcon(double size, Brush fill) => new()
    {
        Data = Geometry.Parse("M13.6,2 L5.2,13.4 L11.4,13.4 L10.2,22 L18.8,10.4 L12.6,10.4 Z"),
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        Fill = fill,
    };
}

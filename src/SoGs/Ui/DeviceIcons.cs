using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using SoGs.Core;

namespace SoGs.Ui;

public static class DeviceIcons
{
    public static string DevicePathData(DeviceKind kind) => kind switch
    {
        DeviceKind.Headset => "M3,18 L3,12 A9,9 0 0,1 21,12 L21,18 M21,19 A2,2 0 0,1 19,21 L18,21 A2,2 0 0,1 16,19 L16,16 A2,2 0 0,1 18,14 L21,14 Z M3,19 A2,2 0 0,0 5,21 L6,21 A2,2 0 0,0 8,19 L8,16 A2,2 0 0,0 6,14 L3,14 Z",
        DeviceKind.Mouse => "M12,3 C8.7,3 6,5.7 6,9 L6,15 C6,18.3 8.7,21 12,21 C15.3,21 18,18.3 18,15 L18,9 C18,5.7 15.3,3 12,3 Z M12,7 L12,11",
        DeviceKind.Controller => "M6.5,6 L17.5,6 C20.2,6 22,8.4 22,11.5 L21.4,16.5 C21.2,18.2 19.8,19.2 18.4,19 C17.3,18.8 16.5,18 15.8,17 L14.8,15.5 L9.2,15.5 L8.2,17 C7.5,18 6.7,18.8 5.6,19 C4.2,19.2 2.8,18.2 2.6,16.5 L2,11.5 C2,8.4 3.8,6 6.5,6 Z M6,11 L10,11 M8,9 L8,13 M15.5,10.5 A0.6,0.6 0 1,0 15.5,10.51 M18,12 A0.6,0.6 0 1,0 18,12.01",
        DeviceKind.Keyboard => "M3,6 L21,6 C21.6,6 22,6.4 22,7 L22,17 C22,17.6 21.6,18 21,18 L3,18 C2.4,18 2,17.6 2,17 L2,7 C2,6.4 2.4,6 3,6 Z M6,10 L7,10 M10,10 L11,10 M14,10 L15,10 M18,10 L19,10 M7,14 L17,14",
        _ => "M5,7 L19,7 C20.1,7 21,7.9 21,9 L21,15 C21,16.1 20.1,17 19,17 L5,17 C3.9,17 3,16.1 3,15 L3,9 C3,7.9 3.9,7 5,7 Z M22,10.5 L22,13.5",
    };

    public static string ConnectionPathData(ConnectionKind conn) => conn switch
    {
        ConnectionKind.Bluetooth => "M6.5,6.5 L17.5,17.5 L12,23 L12,1 L17.5,6.5 L6.5,17.5",
        ConnectionKind.Wired => "M13,2 L4,14 L12,14 L11,22 L20,10 L12,10 Z",
        ConnectionKind.Dongle => "M7,4 L17,4 C18.1,4 19,4.9 19,6 L19,18 C19,19.1 18.1,20 17,20 L7,20 C5.9,20 5,19.1 5,18 L5,6 C5,4.9 5.9,4 7,4 Z M12,8 L12,12",
        _ => "M12,12 m-5,0 a5,5 0 1,0 10,0 a5,5 0 1,0 -10,0",
    };

    public static System.Windows.Shapes.Path CreateDeviceIcon(DeviceKind kind, double size, Brush stroke) => new()
    {
        Data = Geometry.Parse(DevicePathData(kind)),
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        Stroke = stroke,
        StrokeThickness = 1.75,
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
        StrokeThickness = 2.0,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        StrokeLineJoin = PenLineJoin.Round,
    };
}

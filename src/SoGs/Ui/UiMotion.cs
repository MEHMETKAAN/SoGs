using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SoGs.Ui;

/// <summary>
/// Tailored GPU-composited animations (opacity + transform) for distinct SoG's surfaces.
/// </summary>
internal static class UiMotion
{
    public static readonly IEasingFunction EaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction QuintOut = new QuinticEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction EaseInOut = new CubicEase { EasingMode = EasingMode.EaseInOut };

    /// <summary>
    /// Smoothly cascades direct children of a wizard step panel one after another
    /// so headings, cards, and hints flow gracefully into view on step changes.
    /// </summary>
    public static void StaggerPanelChildren(Panel panel, double offsetY = 10, int stepDelayMs = 38, int durationMs = 240)
    {
        int delay = 0;
        foreach (UIElement child in panel.Children)
        {
            if (child.Visibility != Visibility.Visible || child is not FrameworkElement fe)
                continue;

            var translate = new TranslateTransform(0, offsetY);
            fe.RenderTransform = translate;
            fe.Opacity = 0;

            var begin = TimeSpan.FromMilliseconds(delay);
            var dur = TimeSpan.FromMilliseconds(durationMs);

            fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, dur)
            {
                BeginTime = begin,
                EasingFunction = EaseOut,
            });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(offsetY, 0, dur)
            {
                BeginTime = begin,
                EasingFunction = QuintOut,
            });

            delay = Math.Min(delay + stepDelayMs, 220);
        }
    }
}

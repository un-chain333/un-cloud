using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Threading;

namespace Cloud.Desktop;

/// <summary>Entrance animations. Off when Windows has animations switched off.</summary>
internal static class Motion
{
    public static bool Enabled { get; } = SystemAllowsMotion();

    /// <summary>A damped spring that overshoots slightly and settles.</summary>
    private sealed class Spring : Easing
    {
        public override double Ease(double progress) =>
            progress >= 1 ? 1 : 1 - Math.Exp(-7 * progress) * Math.Cos(7 * progress);
    }

    /// <summary>Fades the control in while it travels from <paramref name="from"/> to rest.</summary>
    public static void Enter(Control control, string from = "translateY(8px)")
    {
        if (!Enabled) return;
        control.Transitions = null;
        control.Opacity = 0;
        control.RenderTransform = TransformOperations.Parse(from);
        var transitions = new Transitions
        {
            new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) },
            new TransformOperationsTransition
            {
                Property = Visual.RenderTransformProperty,
                Duration = TimeSpan.FromMilliseconds(420),
                Easing = new Spring(),
            },
        };
        if (control is Border)
            transitions.Add(new BrushTransition { Property = Border.BackgroundProperty, Duration = TimeSpan.FromMilliseconds(120) });
        control.Transitions = transitions;
        Dispatcher.UIThread.Post(() =>
        {
            control.Opacity = 1;
            control.RenderTransform = TransformOperations.Parse("none");
        }, DispatcherPriority.Loaded);
    }

    /// <summary>A short sideways shake for a failure.</summary>
    public static async void Shake(Control control)
    {
        if (!Enabled) return;
        foreach (var x in new[] { -8, 7, -5, 3, 0 })
        {
            control.RenderTransform = TransformOperations.Parse($"translateX({x}px)");
            await Task.Delay(55);
        }
    }

    private static bool SystemAllowsMotion()
    {
        if (!OperatingSystem.IsWindows()) return true;
        const uint getClientAreaAnimation = 0x1042;
        var on = 1;
        return !SystemParametersInfo(getClientAreaAnimation, 0, ref on, 0) || on != 0;
    }

    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint flags);
}

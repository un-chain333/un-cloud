using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Cloud.Desktop;

/// <summary>The Liquid Glass mode: a translucent window, glass panels and the moving light behind them.</summary>
public partial class MainWindow
{
    private GlassBackdrop? _backdrop;
    private bool _glass;
    private bool _glassReady;

    private void InitGlass()
    {
        _backdrop = new GlassBackdrop { IsHitTestVisible = false, IsVisible = false, Opacity = 0 };
        _backdrop.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(450) }];
        ((Grid)Content!).Children.Insert(0, _backdrop);

        PointerMoved += (_, e) =>
        {
            if (_glass) _backdrop.Pointer = e.GetPosition(_backdrop);
        };
        AppSettings.Changed += ApplyGlass;
        ApplyGlass();
    }

    /// <summary>Follows the setting at once. The classic look is the same window with the glass class removed.</summary>
    private async void ApplyGlass()
    {
        var on = AppSettings.Current.GlassMode;
        if (_glassReady && on == _glass) return;
        _glassReady = true;
        _glass = on;

        if (on)
        {
            if (!Classes.Contains("glass")) Classes.Add("glass");
            // The window blurs what is behind it; where that is not supported it stays dark.
            TransparencyLevelHint = [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None];
            Background = Brushes.Transparent;
            _backdrop!.IsVisible = true;
            _backdrop.Active = true;
            _backdrop.Opacity = 1;
            return;
        }

        Classes.Remove("glass");
        TransparencyLevelHint = [WindowTransparencyLevel.None];
        Background = Brush.Parse("#070707");
        _backdrop!.Opacity = 0;
        await Task.Delay(500);
        if (_glass) return;
        _backdrop.Active = false;
        _backdrop.IsVisible = false;
    }
}

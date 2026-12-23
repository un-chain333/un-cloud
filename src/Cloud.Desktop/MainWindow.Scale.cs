using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Cloud.Desktop;

/// <summary>
/// The interface scale (80 to 150 percent). The whole window content is drawn scaled and given a matching
/// layout size, so text, icons and spacing grow together and hit testing stays exact.
/// </summary>
public partial class MainWindow
{
    private const double BaseMinWidth = 640;
    private const double BaseMinHeight = 400;

    private readonly ScaleTransform _contentScale = new(1, 1);
    private int _appliedScale = 100;

    private void InitScale()
    {
        AppSettings.Changed += ApplyScale;
        SizeChanged += (_, _) => FitContent();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == OffScreenMarginProperty) FitContent();
        };
        ApplyScale();
    }

    private void ApplyScale()
    {
        var percent = Math.Clamp(AppSettings.Current.UiScale, 80, 200);
        if (percent == _appliedScale) return;
        var factor = percent / (double)_appliedScale;
        _appliedScale = percent;

        var scale = percent / 100.0;
        MinWidth = BaseMinWidth * scale;
        MinHeight = BaseMinHeight * scale;
        if (WindowState == WindowState.Normal && ClientSize.Width > 0)
            ClientSize = new Size(
                Math.Max(ClientSize.Width * factor, MinWidth),
                Math.Max(ClientSize.Height * factor, MinHeight));
        FitContent();
    }

    private void FitContent()
    {
        if (Content is not Grid root) return;
        var scale = _appliedScale / 100.0;
        if (Math.Abs(scale - 1) < 0.001)
        {
            root.RenderTransform = null;
            root.Width = root.Height = double.NaN;
            root.HorizontalAlignment = HorizontalAlignment.Stretch;
            root.VerticalAlignment = VerticalAlignment.Stretch;
            return;
        }
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;

        var margin = OffScreenMargin;
        root.Margin = margin;
        root.HorizontalAlignment = HorizontalAlignment.Left;
        root.VerticalAlignment = VerticalAlignment.Top;
        root.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative);
        _contentScale.ScaleX = _contentScale.ScaleY = scale;
        root.RenderTransform = _contentScale;
        root.Width = Math.Max(0, (ClientSize.Width - margin.Left - margin.Right) / scale);
        root.Height = Math.Max(0, (ClientSize.Height - margin.Top - margin.Bottom) / scale);
    }
}

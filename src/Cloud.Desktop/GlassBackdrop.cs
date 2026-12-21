using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace Cloud.Desktop;

/// <summary>
/// The layer behind the glass panels: a dark tint, slow colored light and a soft glow that follows the pointer.
/// The glass panels are translucent, so this is what they show. It only runs while the glass mode is on and visible.
/// </summary>
public sealed class GlassBackdrop : Control
{
    private sealed record Blob(IBrush Brush, double SpeedX, double SpeedY, double PhaseX, double PhaseY, double Size);

    private static readonly IBrush Tint = new ImmutableSolidColorBrush(Color.FromArgb(0xA6, 0x08, 0x0A, 0x12));

    private readonly Blob[] _blobs =
    [
        MakeBlob("#3B82F6", 0.55, 0.11, 0.17, 0.0, 1.2, 0.62),
        MakeBlob("#8B5CF6", 0.50, 0.13, 0.09, 2.1, 0.4, 0.58),
        MakeBlob("#14B8A6", 0.45, 0.07, 0.15, 4.0, 3.3, 0.52),
        MakeBlob("#EC4899", 0.40, 0.10, 0.12, 1.0, 5.1, 0.46),
    ];
    private readonly IBrush _glow = new RadialGradientBrush
    {
        GradientStops =
        {
            new GradientStop(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), 0),
            new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 1),
        },
    };

    private bool _active;
    private bool _attached;
    private bool _running;
    private TimeSpan? _last;
    private double _time;
    private Point _pointer;
    private Point _light;
    private bool _hasPointer;
    private DispatcherTimer? _wake;

    /// <summary>Turns the animation on or off. Off means no frames at all.</summary>
    public bool Active
    {
        get => _active;
        set
        {
            _active = value;
            Evaluate();
        }
    }

    /// <summary>Where the pointer is, in this control's coordinates.</summary>
    public Point Pointer
    {
        set
        {
            _pointer = value;
            if (!_hasPointer) _light = value;
            _hasPointer = true;
        }
    }

    private static Blob MakeBlob(string color, double alpha, double sx, double sy, double px, double py, double size)
    {
        var c = Color.Parse(color);
        var brush = new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(alpha * 255 * 0.55), c.R, c.G, c.B), 0),
                new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1),
            },
        };
        return new Blob(brush, sx, sy, px, py, size);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Evaluate();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        _running = false;
        _wake?.Stop();
    }

    private void Evaluate()
    {
        if (!_attached || !_active)
        {
            _running = false;
            _wake?.Stop();
            return;
        }
        if (!Motion.Enabled)
        {
            // Reduced motion: a still picture.
            _running = false;
            InvalidateVisual();
            return;
        }
        if (!IsEffectivelyVisible)
        {
            Wait();
            return;
        }
        if (_running) return;
        _running = true;
        _last = null;
        if (TopLevel.GetTopLevel(this) is { } top) top.RequestAnimationFrame(Frame);
        else _running = false;
    }

    /// <summary>While the window is hidden nothing is drawn; this only looks once a second.</summary>
    private void Wait()
    {
        _running = false;
        _wake ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _wake.Tick -= OnWake;
        _wake.Tick += OnWake;
        _wake.Start();
    }

    private void OnWake(object? sender, EventArgs e)
    {
        if (_attached && _active && !IsEffectivelyVisible) return;
        _wake?.Stop();
        Evaluate();
    }

    private void Frame(TimeSpan now)
    {
        if (!_running) return;
        if (!_attached || !_active) { _running = false; return; }
        if (!IsEffectivelyVisible) { Wait(); return; }

        var dt = _last is { } last ? Math.Clamp((now - last).TotalSeconds, 0, 0.05) : 0;
        _last = now;
        _time += dt;
        // The glow trails the pointer a little, which makes it feel liquid.
        var follow = Math.Min(1, dt * 5);
        _light = new Point(_light.X + (_pointer.X - _light.X) * follow, _light.Y + (_pointer.Y - _light.Y) * follow);
        InvalidateVisual();

        if (TopLevel.GetTopLevel(this) is { } top) top.RequestAnimationFrame(Frame);
        else _running = false;
    }

    public override void Render(DrawingContext context)
    {
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0) return;

        context.DrawRectangle(Tint, null, new Rect(0, 0, width, height));
        var reach = Math.Max(width, height);
        foreach (var blob in _blobs)
        {
            var x = width * (0.5 + 0.40 * Math.Sin(_time * blob.SpeedX + blob.PhaseX));
            var y = height * (0.5 + 0.40 * Math.Cos(_time * blob.SpeedY + blob.PhaseY));
            var radius = reach * blob.Size;
            context.DrawEllipse(blob.Brush, null, new Point(x, y), radius, radius);
        }
        if (_hasPointer) context.DrawEllipse(_glow, null, _light, 260, 260);
    }
}

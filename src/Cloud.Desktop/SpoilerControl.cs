using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;

namespace Cloud.Desktop;

/// <summary>
/// Hides its content behind a shimmering cloud of particles, like a spoiler in Telegram.
/// Follows the "Hide device IP addresses" setting. A click opens it for a few seconds
/// with a ripple that blows the particles away from the pressed point.
/// </summary>
public sealed class SpoilerControl : ContentControl
{
    private enum Phase { Plain, Covered, Revealing, Revealed, Closing }

    private struct Particle
    {
        public double X, Y, Vx, Vy, Age, Life, Radius;
    }

    private const double RevealSeconds = 0.55;
    private const double CloseSeconds = 0.45;
    private const double OpenSeconds = 5;
    private const double Edge = 14;        // softness of the ripple's rim, in pixels
    private const double PixelsPerParticle = 7;
    private const int Levels = 12;

    /// <summary>Addresses opened a moment ago stay open when the list is rebuilt.</summary>
    private static readonly Dictionary<string, DateTime> OpenUntil = [];
    private static readonly Cursor Hand = new(StandardCursorType.Hand);

    private readonly Random _random = new();
    private Particle[] _particles = [];
    private IBrush[] _levels = [];
    private Color _levelsColor;
    private Phase _phase = Phase.Plain;
    private bool _attached;
    private bool _running;
    private TimeSpan? _last;
    private double _phaseTime;
    private double _textOpacity = 1;
    private Point _origin;
    private double _farthest;
    private double _radius;
    private DispatcherTimer? _closeTimer;
    private DispatcherTimer? _wakeTimer;

    public SpoilerControl()
    {
        Background = Brushes.Transparent; // so that the whole area takes clicks
    }

    /// <summary>Identifies the content across rebuilds of the list, for example a device id.</summary>
    public string? Key { get; set; }

    /// <summary>False keeps the content hidden whatever is clicked, for places where it must not open.</summary>
    public bool CanReveal { get; set; } = true;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        AppSettings.Changed += Apply;
        Apply();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        AppSettings.Changed -= Apply;
        _running = false;
        _closeTimer?.Stop();
        _wakeTimer?.Stop();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ContentProperty) ApplyTextOpacity();
        else if (change.Property == ForegroundProperty) InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (CanReveal && _phase == Phase.Covered && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            Reveal(e.GetPosition(this));
    }

    // ---- State ----

    /// <summary>Follows the setting. With it off nothing runs at all.</summary>
    private void Apply()
    {
        if (!AppSettings.Current.HideDeviceIps)
        {
            SetPhase(Phase.Plain);
            return;
        }
        if (_phase != Phase.Plain) return;

        var remaining = Key is not null && OpenUntil.TryGetValue(Key, out var until)
            ? (until - DateTime.UtcNow).TotalSeconds
            : 0;
        if (remaining > 0)
        {
            SetPhase(Phase.Revealed);
            StartCloseTimer(remaining);
        }
        else
        {
            SetPhase(Phase.Covered);
        }
    }

    private void SetPhase(Phase phase)
    {
        _phase = phase;
        _phaseTime = 0;
        _textOpacity = phase is Phase.Plain or Phase.Revealed ? 1 : phase == Phase.Covered ? 0 : _textOpacity;
        if (phase is Phase.Plain or Phase.Covered)
        {
            _closeTimer?.Stop();
            if (phase == Phase.Plain && Key is not null) OpenUntil.Remove(Key);
        }
        Cursor = phase == Phase.Covered && CanReveal ? Hand : null;
        ApplyTextOpacity();
        InvalidateVisual();
        EvaluateLoop();
    }

    private void Reveal(Point at)
    {
        _origin = at;
        var size = Bounds.Size;
        _farthest = new[]
        {
            Distance(at, new Point(0, 0)), Distance(at, new Point(size.Width, 0)),
            Distance(at, new Point(0, size.Height)), Distance(at, new Point(size.Width, size.Height)),
        }.Max();
        _radius = 0;
        SetPhase(Phase.Revealing);
        if (Key is not null) OpenUntil[Key] = DateTime.UtcNow.AddSeconds(OpenSeconds);
        StartCloseTimer(OpenSeconds);
    }

    private void StartCloseTimer(double seconds)
    {
        _closeTimer?.Stop();
        _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer?.Stop();
            Close();
        };
        _closeTimer.Start();
    }

    private void Close()
    {
        if (Key is not null) OpenUntil.Remove(Key);
        if (!AppSettings.Current.HideDeviceIps) SetPhase(Phase.Plain);
        else if (_phase is Phase.Revealing or Phase.Revealed) SetPhase(Phase.Closing);
    }

    private void ApplyTextOpacity()
    {
        // The text keeps its place, only its opacity changes, so the layout never jumps.
        if (Content is Visual content) content.Opacity = _textOpacity;
    }

    // ---- Animation ----

    private bool NeedsFrames => _phase is Phase.Covered or Phase.Revealing or Phase.Closing;

    private void EvaluateLoop()
    {
        if (!_attached || !NeedsFrames)
        {
            _running = false;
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

    /// <summary>While the window is hidden no frames are drawn; this only checks once a second.</summary>
    private void Wait()
    {
        _running = false;
        _wakeTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _wakeTimer.Tick -= OnWake;
        _wakeTimer.Tick += OnWake;
        _wakeTimer.Start();
    }

    private void OnWake(object? sender, EventArgs e)
    {
        if (_attached && NeedsFrames && !IsEffectivelyVisible) return;
        _wakeTimer?.Stop();
        EvaluateLoop();
    }

    private void Frame(TimeSpan now)
    {
        if (!_running) return;
        if (!_attached || !NeedsFrames) { _running = false; return; }
        if (!IsEffectivelyVisible) { Wait(); return; }

        var dt = _last is { } last ? Math.Clamp((now - last).TotalSeconds, 0, 0.05) : 0;
        _last = now;
        Step(dt);
        InvalidateVisual();

        if (NeedsFrames && TopLevel.GetTopLevel(this) is { } top) top.RequestAnimationFrame(Frame);
        else _running = false;
    }

    private void Step(double dt)
    {
        EnsureParticles();
        var width = Bounds.Width;
        var height = Bounds.Height;
        for (var i = 0; i < _particles.Length; i++)
        {
            ref var p = ref _particles[i];
            p.Age += dt;
            // A little wandering on top of the drift makes the dust restless.
            p.Vx += (_random.NextDouble() - 0.5) * 36 * dt;
            p.Vy += (_random.NextDouble() - 0.5) * 36 * dt;
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;
            if (p.Age >= p.Life || p.X < 0 || p.X > width || p.Y < 0 || p.Y > height)
                Spawn(ref p, initial: false);
        }

        _phaseTime += dt;
        if (_phase == Phase.Revealing)
        {
            var t = Math.Clamp(_phaseTime / RevealSeconds, 0, 1);
            _radius = t * (_farthest + Edge);
            _textOpacity = Smooth(t);
            ApplyTextOpacity();
            if (t >= 1) SetPhase(Phase.Revealed);
        }
        else if (_phase == Phase.Closing)
        {
            var t = Math.Clamp(_phaseTime / CloseSeconds, 0, 1);
            _textOpacity = 1 - Smooth(t);
            ApplyTextOpacity();
            if (t >= 1) SetPhase(Phase.Covered);
        }
    }

    private void EnsureParticles()
    {
        var area = Bounds.Width * Bounds.Height;
        var target = area <= 0 ? 0 : (int)Math.Clamp(area / PixelsPerParticle, 8, 600);
        if (target == _particles.Length) return;

        var old = _particles.Length;
        Array.Resize(ref _particles, target);
        for (var i = old; i < target; i++) Spawn(ref _particles[i], initial: true);
    }

    private void Spawn(ref Particle p, bool initial)
    {
        var angle = _random.NextDouble() * Math.Tau;
        var speed = 3 + _random.NextDouble() * 9;
        p.X = _random.NextDouble() * Bounds.Width;
        p.Y = _random.NextDouble() * Bounds.Height;
        p.Vx = Math.Cos(angle) * speed;
        p.Vy = Math.Sin(angle) * speed;
        p.Life = 0.5 + _random.NextDouble();
        p.Age = initial ? _random.NextDouble() * p.Life : 0; // so they do not all pulse together
        p.Radius = 0.55 + _random.NextDouble() * 0.5;
    }

    // ---- Drawing ----

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_phase is Phase.Plain or Phase.Revealed || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        EnsureParticles();
        EnsureLevels();
        using var clip = context.PushClip(new Rect(Bounds.Size));
        var closing = _phase == Phase.Closing ? Smooth(Math.Clamp(_phaseTime / CloseSeconds, 0, 1)) : 1;

        foreach (var p in _particles)
        {
            // Rises and fades out over the life of the particle.
            var alpha = Math.Sin(Math.PI * Math.Clamp(p.Age / p.Life, 0, 1));
            alpha *= _phase switch
            {
                Phase.Revealing => Math.Clamp((Distance(new Point(p.X, p.Y), _origin) - _radius) / Edge, 0, 1),
                Phase.Closing => closing,
                _ => 1,
            };
            var level = (int)(alpha * (Levels - 1) + 0.5);
            if (level <= 0) continue;
            context.DrawEllipse(_levels[level], null, new Point(p.X, p.Y), p.Radius, p.Radius);
        }
    }

    /// <summary>A few ready brushes instead of a new one for every particle in every frame.</summary>
    private void EnsureLevels()
    {
        var color = (Foreground as ISolidColorBrush)?.Color ?? Color.Parse("#A0A0A0");
        if (_levels.Length == Levels && color == _levelsColor) return;
        _levelsColor = color;
        _levels = new IBrush[Levels];
        for (var i = 0; i < Levels; i++)
        {
            var alpha = (byte)(color.A * 0.95 * i / (Levels - 1));
            _levels[i] = new ImmutableSolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        }
    }

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    private static double Distance(Point a, Point b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}

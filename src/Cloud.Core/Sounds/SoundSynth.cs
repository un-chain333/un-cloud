// The phrases, packs and synthesis are ported from Donut Browser, src/lib/ui-sounds.ts
// (Copyright (C) 2025 zhom, AGPL-3.0). This file stays under AGPL-3.0.

using System.Numerics;

namespace Cloud.Core.Sounds;

public enum SoundTheme { Soft, Crisp, Retro }

public enum UiSound
{
    Tap, ToggleOn, ToggleOff, Open, Close, Drop, Success, Error, Trash, Launch, Download, Attention,
    Warning, Copy, Restore, Stop, Synced, Crunch,
}

/// <summary>
/// Short interface sounds, synthesized when needed; nothing is recorded. The math follows what
/// the original asks of Web Audio: envelopes, filters and the short convolution room.
/// </summary>
public static class SoundSynth
{
    private const int Rate = 44100;
    private const double Floor = 0.0001;   // where the exponential fade of a voice ends
    private const double RoomTail = 0.4;   // seconds the room rings after the last voice

    private sealed record Note(int Step, double At, double Length, double Level, double Slide = 0);
    private sealed record Phrase(Note[] Notes, double Touch = 0, (double Length, double Level, double Frequency)? Air = null,
        double Jitter = 0.008);
    private sealed record Pack(double Root, bool Square, (double Ratio, double Level, double Length)? Partial,
        double Attack, double Length, double Tempo, double Level,
        (double Frequency, double Q, double Level, double Length) Touch, double Lowpass, double Room, double Width);

    private static Pack PackOf(SoundTheme theme) => theme switch
    {
        SoundTheme.Crisp => new(659.25, false, (2.76, 0.3, 0.3), 0.0015, 0.7, 0.85, 0.8, (4200, 1.6, 1.1, 0.007), 11000, 0.1, 0.2),
        SoundTheme.Retro => new(587.33, true, null, 0.002, 0.85, 0.9, 0.45, (5200, 0.6, 0.6, 0.008), 3000, 0, 0),
        _ => new(587.33, false, (2, 0.2, 0.45), 0.004, 1, 1, 1, (2000, 0.8, 1, 0.012), 5200, 0.2, 0.35),
    };

    private static Phrase PhraseOf(UiSound sound) => sound switch
    {
        UiSound.Tap => new([new(4, 0, 0.026, 0.75, -2)], 0.9, Jitter: 0.035),
        UiSound.ToggleOn => new([new(4, 0, 0.03, 0.7), new(7, 0.045, 0.045, 0.65)], 0.5),
        UiSound.ToggleOff => new([new(7, 0, 0.03, 0.65), new(4, 0.045, 0.045, 0.6)], 0.5),
        UiSound.Open => new([new(3, 0, 0.07, 0.3, 2)], Air: (0.07, 0.3, 1800)),
        UiSound.Close => new([new(3, 0, 0.06, 0.28, -2)], Air: (0.06, 0.28, 1400)),
        UiSound.Drop => new([new(-3, 0, 0.07, 0.9, -3), new(2, 0, 0.03, 0.25)], 0.7, Jitter: 0.02),
        UiSound.Success => new([new(3, 0, 0.08, 0.65), new(5, 0.06, 0.09, 0.65), new(7, 0.12, 0.18, 0.6)]),
        UiSound.Error => new([new(-2, 0, 0.11, 0.9, -0.6), new(-3, 0.1, 0.17, 0.85, -0.8)]),
        UiSound.Warning => new([new(1, 0, 0.09, 0.7), new(1, 0.12, 0.12, 0.65)]),
        UiSound.Copy => new([new(7, 0, 0.03, 0.5), new(7, 0.055, 0.04, 0.45)], 0.35),
        UiSound.Trash => new([new(0, 0, 0.12, 0.5, -5)], Air: (0.09, 0.5, 1100)),
        UiSound.Restore => new([new(0, 0, 0.1, 0.45, 5), new(7, 0.08, 0.12, 0.4)], Air: (0.07, 0.3, 1600)),
        UiSound.Launch => new([new(0, 0, 0.06, 0.5), new(3, 0.04, 0.06, 0.55), new(5, 0.08, 0.07, 0.55), new(8, 0.12, 0.2, 0.5)]),
        UiSound.Stop => new([new(5, 0, 0.07, 0.5), new(3, 0.05, 0.08, 0.5), new(0, 0.1, 0.16, 0.5)]),
        UiSound.Synced => new([new(5, 0, 0.08, 0.5), new(3, 0.07, 0.08, 0.45), new(7, 0.14, 0.18, 0.5)]),
        UiSound.Download => new([new(8, 0, 0.08, 0.45), new(5, 0.08, 0.24, 0.6)], 0.25),
        UiSound.Attention => new([new(5, 0, 0.12, 0.55), new(9, 0.11, 0.26, 0.55)]),
        UiSound.Crunch => new([new(-4, 0, 0.05, 0.6, -4)], 1, (0.09, 0.9, 2600), 0.06),
        _ => throw new ArgumentOutOfRangeException(nameof(sound)),
    };

    /// <summary>A step on the major pentatonic scale of the root.</summary>
    private static double Frequency(double root, int step)
    {
        int[] scale = [0, 2, 4, 7, 9];
        var octave = (int)Math.Floor(step / 5.0);
        return root * Math.Pow(2, (octave * 12 + scale[step - octave * 5]) / 12.0);
    }

    /// <summary>
    /// A mono 16-bit WAV file. Volume is 0 to 100; loudness follows its square.
    /// With <paramref name="variation"/> the pitch and level move a little, as on every play in the original.
    /// </summary>
    public static byte[] Render(UiSound sound, SoundTheme theme, int volume, Random? variation = null)
    {
        var pack = PackOf(theme);
        var phrase = PhraseOf(sound);
        var pitch = variation is null ? 1 : 1 + (variation.NextDouble() - 0.5) * 2 * phrase.Jitter;
        var loudness = variation is null ? 1 : 1 + (variation.NextDouble() - 0.5) * 0.16;
        var random = new Random(variation?.Next() ?? 7);
        var mix = new double[Rate]; // one second is longer than any phrase with its room
        var end = 0;

        void Voice(double delay, double attack, double decay, double peak, Func<double, double> sample, double gain = 1)
        {
            var start = (int)(delay * Rate);
            var count = (int)((attack + decay) * Rate);
            for (var i = 0; i < count && start + i < mix.Length; i++)
            {
                var t = i / (double)Rate;
                // A linear rise to the peak, then an exponential fall to the floor.
                var envelope = t < attack ? peak * t / attack : peak * Math.Pow(Floor / peak, (t - attack) / decay);
                mix[start + i] += gain * envelope * sample(t);
                end = Math.Max(end, start + i + 1);
            }
        }

        Func<double, double> Tone(double from, double to, double length, bool square)
        {
            var phase = 0.0;
            return t =>
            {
                var value = Math.Sin(phase);
                phase += 2 * Math.PI * from * pitch * Math.Pow(to / from, Math.Min(t / length, 1)) / Rate;
                return square ? (value >= 0 ? 1 : -1) : value;
            };
        }

        Func<double, double> Noise(double frequency, double q)
        {
            var filter = Biquad.BandPass(frequency * pitch, q);
            return _ => filter.Next(random.NextDouble() * 2 - 1);
        }

        foreach (var note in phrase.Notes)
        {
            var from = Frequency(pack.Root, note.Step);
            var to = from * Math.Pow(2, note.Slide / 12);
            var decay = note.Length * pack.Length;
            var peak = 0.08 * note.Level * pack.Level;
            var delay = note.At * pack.Tempo;
            // The original spreads notes left and right. This is what an equal-power pan leaves in mono.
            var pan = Math.Clamp((note.Step - 4) / 8.0, -1, 1) * pack.Width;
            var angle = (pan + 1) * Math.PI / 4;
            var folded = pan == 0 ? 1 : (Math.Cos(angle) + Math.Sin(angle)) / 2;

            Voice(delay, pack.Attack, decay, peak, Tone(from, to, pack.Attack + decay, pack.Square), folded);
            if (pack.Partial is { } partial)
                Voice(delay, pack.Attack, decay * partial.Length, peak * partial.Level,
                    Tone(from * partial.Ratio, to * partial.Ratio, pack.Attack + decay * partial.Length, false), folded);
        }
        if (phrase.Touch > 0)
            Voice(0, 0.001, pack.Touch.Length, 0.045 * phrase.Touch * pack.Touch.Level, Noise(pack.Touch.Frequency, pack.Touch.Q));
        if (phrase.Air is { } air)
            Voice(0, air.Length * 0.35, air.Length * 0.65, 0.06 * air.Level, Noise(air.Frequency, 0.7));

        var length = Math.Min(mix.Length, end + (int)((pack.Room > 0 ? RoomTail : 0.02) * Rate));
        // Web Audio reads the Q of a low-pass in decibels.
        var lowpass = Biquad.LowPass(pack.Lowpass, Math.Pow(10, 0.5 / 20));
        var signal = new double[length];
        for (var i = 0; i < length; i++) signal[i] = lowpass.Next(mix[i]);
        if (pack.Room > 0)
        {
            var wet = Convolve(signal, RoomImpulse.Value);
            for (var i = 0; i < length; i++) signal[i] += pack.Room * wet[i];
        }

        var ratio = Math.Clamp(volume, 0, 100) / 60.0;
        var master = 0.6 * ratio * ratio * loudness * 2.5; // the boost makes up for quiet desktop output
        return Wav(signal, master);
    }

    /// <summary>
    /// The room of the original: smoothed, decaying noise, one channel per ear, scaled the way a
    /// Web Audio ConvolverNode normalizes its impulse, then folded to mono.
    /// </summary>
    private static readonly Lazy<double[]> RoomImpulse = new(() =>
    {
        var random = new Random(11);
        var length = (int)Math.Ceiling(Rate * RoomTail);
        var mono = new double[length];
        var power = 0.0;
        for (var channel = 0; channel < 2; channel++)
        {
            var smooth = 0.0;
            for (var i = 0; i < length; i++)
            {
                smooth += 0.25 * (random.NextDouble() * 2 - 1 - smooth);
                var sample = smooth * Math.Exp(-i / (double)Rate / 0.085);
                power += sample * sample;
                mono[i] += sample / 2;
            }
        }
        var scale = 0.00125 / Math.Max(Math.Sqrt(power / (2 * length)), 0.000125);
        for (var i = 0; i < length; i++) mono[i] *= scale;
        return mono;
    });

    /// <summary>Convolution through the FFT; the result is as long as the signal plus the impulse.</summary>
    private static double[] Convolve(double[] signal, double[] impulse)
    {
        var size = (int)BitOperations.RoundUpToPowerOf2((uint)(signal.Length + impulse.Length));
        var a = new Complex[size];
        var b = new Complex[size];
        for (var i = 0; i < signal.Length; i++) a[i] = signal[i];
        for (var i = 0; i < impulse.Length; i++) b[i] = impulse[i];
        Fft(a);
        Fft(b);
        for (var i = 0; i < size; i++) a[i] = Complex.Conjugate(a[i] * b[i]);
        Fft(a); // the inverse: conjugate, transform, divide by the size
        var result = new double[size];
        for (var i = 0; i < size; i++) result[i] = a[i].Real / size;
        return result;
    }

    private static void Fft(Complex[] data)
    {
        var n = data.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (data[i], data[j]) = (data[j], data[i]);
        }
        for (var half = 1; half < n; half <<= 1)
        {
            var step = Complex.FromPolarCoordinates(1, -Math.PI / half);
            for (var start = 0; start < n; start += half * 2)
            {
                var twiddle = Complex.One;
                for (var i = start; i < start + half; i++)
                {
                    var odd = data[i + half] * twiddle;
                    data[i + half] = data[i] - odd;
                    data[i] += odd;
                    twiddle *= step;
                }
            }
        }
    }

    private static byte[] Wav(double[] samples, double gain)
    {
        using var stream = new MemoryStream();
        using var wav = new BinaryWriter(stream);
        wav.Write("RIFF"u8);
        wav.Write(36 + samples.Length * 2);
        wav.Write("WAVEfmt "u8);
        wav.Write(16);
        wav.Write((short)1);
        wav.Write((short)1);
        wav.Write(Rate);
        wav.Write(Rate * 2);
        wav.Write((short)2);
        wav.Write((short)16);
        wav.Write("data"u8);
        wav.Write(samples.Length * 2);
        foreach (var sample in samples)
            wav.Write((short)(Math.Clamp(sample * gain, -1, 1) * short.MaxValue));
        wav.Flush();
        return stream.ToArray();
    }

    private sealed class Biquad(double b0, double b1, double b2, double a1, double a2)
    {
        private double _x1, _x2, _y1, _y2;

        public double Next(double x)
        {
            var y = b0 * x + b1 * _x1 + b2 * _x2 - a1 * _y1 - a2 * _y2;
            (_x2, _x1, _y2, _y1) = (_x1, x, _y1, y);
            return y;
        }

        public static Biquad LowPass(double frequency, double q)
        {
            var (cos, alpha) = Angle(frequency, q);
            var a0 = 1 + alpha;
            return new((1 - cos) / 2 / a0, (1 - cos) / a0, (1 - cos) / 2 / a0, -2 * cos / a0, (1 - alpha) / a0);
        }

        public static Biquad BandPass(double frequency, double q)
        {
            var (cos, alpha) = Angle(frequency, q);
            var a0 = 1 + alpha;
            return new(alpha / a0, 0, -alpha / a0, -2 * cos / a0, (1 - alpha) / a0);
        }

        private static (double, double) Angle(double frequency, double q)
        {
            var w = 2 * Math.PI * frequency / Rate;
            return (Math.Cos(w), Math.Sin(w) / (2 * q));
        }
    }
}

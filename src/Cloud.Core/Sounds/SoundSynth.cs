// The phrases and packs are ported from Donut Browser, src/lib/ui-sounds.ts
// (Copyright (C) 2025 zhom, AGPL-3.0). This file stays under AGPL-3.0.

namespace Cloud.Core.Sounds;

public enum SoundTheme { Soft, Crisp, Retro }

public enum UiSound { Tap, ToggleOn, ToggleOff, Open, Close, Drop, Success, Error, Trash, Launch, Download, Attention }

/// <summary>Short interface sounds, synthesized when needed; nothing is recorded.</summary>
public static class SoundSynth
{
    private const int Rate = 44100;

    private sealed record Note(int Step, double At, double Length, double Level, double Slide = 0);
    private sealed record Phrase(Note[] Notes, double Touch = 0, (double Length, double Level, double Frequency)? Air = null);
    private sealed record Pack(double Root, bool Square, (double Ratio, double Level, double Length)? Partial,
        double Attack, double Length, double Tempo, double Level,
        (double Frequency, double Q, double Level, double Length) Touch, double Lowpass, double Room);

    private static Pack PackOf(SoundTheme theme) => theme switch
    {
        SoundTheme.Crisp => new(659.25, false, (2.76, 0.3, 0.3), 0.0015, 0.7, 0.85, 0.8, (4200, 1.6, 1.1, 0.007), 11000, 0.1),
        SoundTheme.Retro => new(587.33, true, null, 0.002, 0.85, 0.9, 0.45, (5200, 0.6, 0.6, 0.008), 3000, 0),
        _ => new(587.33, false, (2, 0.2, 0.45), 0.004, 1, 1, 1, (2000, 0.8, 1, 0.012), 5200, 0.2),
    };

    private static Phrase PhraseOf(UiSound sound) => sound switch
    {
        UiSound.Tap => new([new(4, 0, 0.026, 0.75, -2)], 0.9),
        UiSound.ToggleOn => new([new(4, 0, 0.03, 0.7), new(7, 0.045, 0.045, 0.65)], 0.5),
        UiSound.ToggleOff => new([new(7, 0, 0.03, 0.65), new(4, 0.045, 0.045, 0.6)], 0.5),
        UiSound.Open => new([new(3, 0, 0.07, 0.3, 2)], Air: (0.07, 0.3, 1800)),
        UiSound.Close => new([new(3, 0, 0.06, 0.28, -2)], Air: (0.06, 0.28, 1400)),
        UiSound.Drop => new([new(-3, 0, 0.07, 0.9, -3), new(2, 0, 0.03, 0.25)], 0.7),
        UiSound.Success => new([new(3, 0, 0.08, 0.65), new(5, 0.06, 0.09, 0.65), new(7, 0.12, 0.18, 0.6)]),
        UiSound.Error => new([new(-2, 0, 0.11, 0.9, -0.6), new(-3, 0.1, 0.17, 0.85, -0.8)]),
        UiSound.Trash => new([new(0, 0, 0.12, 0.5, -5)], Air: (0.09, 0.5, 1100)),
        UiSound.Launch => new([new(0, 0, 0.06, 0.5), new(3, 0.04, 0.06, 0.55), new(5, 0.08, 0.07, 0.55), new(8, 0.12, 0.2, 0.5)]),
        UiSound.Download => new([new(8, 0, 0.08, 0.45), new(5, 0.08, 0.24, 0.6)], 0.25),
        _ => new([new(5, 0, 0.12, 0.55), new(9, 0.11, 0.26, 0.55)]),
    };

    /// <summary>A step on the major pentatonic scale of the root.</summary>
    private static double Frequency(double root, int step)
    {
        int[] scale = [0, 2, 4, 7, 9];
        var octave = (int)Math.Floor(step / 5.0);
        return root * Math.Pow(2, (octave * 12 + scale[step - octave * 5]) / 12.0);
    }

    /// <summary>A mono 16-bit WAV file. Volume is 0 to 100; loudness follows its square.</summary>
    public static byte[] Render(UiSound sound, SoundTheme theme, int volume)
    {
        var pack = PackOf(theme);
        var phrase = PhraseOf(sound);
        var mix = new float[Rate]; // one second is longer than any phrase with its echo
        var end = 0;
        var random = new Random(7);

        void Voice(double delay, double attack, double decay, double peak, Func<double, double> sample)
        {
            var start = (int)(delay * Rate);
            var count = (int)((attack + decay) * Rate);
            for (var i = 0; i < count && start + i < mix.Length; i++)
            {
                var t = i / (double)Rate;
                var envelope = t < attack ? t / attack : Math.Pow(0.001, (t - attack) / decay);
                mix[start + i] += (float)(peak * envelope * sample(t));
                end = Math.Max(end, start + i + 1);
            }
        }

        Func<double, double> Tone(double from, double to, double length, bool square)
        {
            var phase = 0.0;
            return t =>
            {
                phase += 2 * Math.PI * from * Math.Pow(to / from, Math.Min(t / length, 1)) / Rate;
                var value = Math.Sin(phase);
                return square ? Math.Sign(value) : value;
            };
        }

        Func<double, double> Noise(double frequency, double q)
        {
            var filter = Biquad.BandPass(frequency, q);
            return _ => filter.Next(random.NextDouble() * 2 - 1);
        }

        foreach (var note in phrase.Notes)
        {
            var from = Frequency(pack.Root, note.Step);
            var to = from * Math.Pow(2, note.Slide / 12);
            var decay = note.Length * pack.Length;
            var peak = 0.08 * note.Level * pack.Level;
            var delay = note.At * pack.Tempo;
            Voice(delay, pack.Attack, decay, peak, Tone(from, to, pack.Attack + decay, pack.Square));
            if (pack.Partial is { } partial)
                Voice(delay, pack.Attack, decay * partial.Length, peak * partial.Level,
                    Tone(from * partial.Ratio, to * partial.Ratio, pack.Attack + decay, false));
        }
        if (phrase.Touch > 0)
            Voice(0, 0.001, pack.Touch.Length, 0.045 * phrase.Touch * pack.Touch.Level, Noise(pack.Touch.Frequency, pack.Touch.Q));
        if (phrase.Air is { } air)
            Voice(0, air.Length * 0.35, air.Length * 0.65, 0.06 * air.Level, Noise(air.Frequency, 0.7));

        var lowpass = Biquad.LowPass(pack.Lowpass, 0.707);
        var length = Math.Min(mix.Length, end + Rate / 10);
        for (var i = 0; i < length; i++) mix[i] = (float)lowpass.Next(mix[i]);
        if (pack.Room > 0)
            foreach (var (seconds, level) in new[] { (0.023, 1.0), (0.041, 0.6), (0.067, 0.35) })
            {
                var offset = (int)(seconds * Rate);
                for (var i = length - 1; i >= offset; i--) mix[i] += (float)(mix[i - offset] * pack.Room * level);
            }

        var ratio = Math.Clamp(volume, 0, 100) / 60.0;
        var gain = 0.6 * ratio * ratio * 2.5; // the boost makes up for quiet desktop output
        using var stream = new MemoryStream();
        using var wav = new BinaryWriter(stream);
        wav.Write("RIFF"u8);
        wav.Write(36 + length * 2);
        wav.Write("WAVEfmt "u8);
        wav.Write(16);
        wav.Write((short)1);
        wav.Write((short)1);
        wav.Write(Rate);
        wav.Write(Rate * 2);
        wav.Write((short)2);
        wav.Write((short)16);
        wav.Write("data"u8);
        wav.Write(length * 2);
        for (var i = 0; i < length; i++)
            wav.Write((short)(Math.Clamp(mix[i] * gain, -1, 1) * short.MaxValue));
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

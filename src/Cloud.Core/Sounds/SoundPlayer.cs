using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;

namespace Cloud.Core.Sounds;

/// <summary>
/// Plays the synthesized sounds without blocking: System.Media.SoundPlayer from memory on Windows,
/// the system's own player and a temporary file on macOS and Linux. Call it from the UI thread.
/// </summary>
public sealed class SoundPlayer
{
    private const int Variants = 4;   // slightly different takes, so presses never sound like one sample

    private readonly string _settingsPath;
    private readonly Dictionary<UiSound, long> _last = [];
    private readonly Dictionary<(UiSound, SoundTheme, int), Take> _takes = [];
    private int _volume;
    private long _busyUntil;
    private string? _temporary;
    private string? _linuxPlayer;

    private sealed class Take(byte[] wav)
    {
        public byte[] Wav { get; } = wav;
        public object? Windows { get; set; }
        public string? File { get; set; }
    }

    public SoundPlayer(string dataDirectory)
    {
        _settingsPath = Path.Combine(dataDirectory, "sounds.json");
        Settings = SoundSettings.Load(_settingsPath);
    }

    public SoundSettings Settings { get; }

    public void Save() => Settings.Save(_settingsPath);

    public void Play(UiSound sound)
    {
        if (!Settings.Allows(sound)) return;
        var now = Environment.TickCount64;
        if (_last.TryGetValue(sound, out var last) && now - last < GapOf(sound)) return;
        _last[sound] = now;
        Output(sound, Settings.Theme);
    }

    /// <summary>For the Play buttons in settings: heard even with sounds switched off.</summary>
    public void Preview(SoundTheme theme) => Output(UiSound.Success, theme);

    public void Preview(UiSound sound) => Output(sound, Settings.Theme);

    /// <summary>The shortest time between two plays of one sound, in ms.</summary>
    private static int GapOf(UiSound sound) => sound switch
    {
        UiSound.Tap => 35,
        UiSound.ToggleOn or UiSound.ToggleOff => 60,
        UiSound.Crunch => 80,
        UiSound.Open or UiSound.Close => 120,
        UiSound.Drop => 150,
        UiSound.Copy => 250,
        UiSound.Trash or UiSound.Restore => 400,
        UiSound.Success or UiSound.Error or UiSound.Warning => 1200,
        UiSound.Launch or UiSound.Stop => 1500,
        UiSound.Synced or UiSound.Download => 2000,
        _ => 3000,
    };

    private void Output(UiSound sound, SoundTheme theme)
    {
        if (Settings.Volume <= 0) return;
        // One sound at a time here, so a window closing must not cut off "deleted" or "done".
        var minor = SoundSettings.CategoryOf(sound) == SoundCategory.Interface;
        var now = Environment.TickCount64;
        if (minor && now < _busyUntil) return;
        try
        {
            var take = TakeOf(sound, theme);
            if (!minor) _busyUntil = now + Math.Max(100, (take.Wav.Length - 44) / 88 - 350);
            if (OperatingSystem.IsWindows()) PlayOnWindows(take);
            else PlayOnUnix(take);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            // A sound is never worth an error.
        }
    }

    private Take TakeOf(UiSound sound, SoundTheme theme)
    {
        if (_volume != Settings.Volume)
        {
            _takes.Clear();
            _volume = Settings.Volume;
        }
        var key = (sound, theme, Random.Shared.Next(Variants));
        if (!_takes.TryGetValue(key, out var take))
            _takes[key] = take = new Take(SoundSynth.Render(sound, theme, _volume, Random.Shared));
        return take;
    }

    [SupportedOSPlatform("windows")]
    private static void PlayOnWindows(Take take)
    {
        // Kept with its take: Windows reads the samples from memory while it plays.
        if (take.Windows is not System.Media.SoundPlayer player)
        {
            player = new System.Media.SoundPlayer(new MemoryStream(take.Wav));
            player.Load();
            take.Windows = player;
        }
        player.Play();
    }

    private void PlayOnUnix(Take take)
    {
        if (take.File is null || !File.Exists(take.File))
        {
            _temporary ??= Directory.CreateTempSubdirectory("un-cloud-sounds-").FullName;
            take.File = Path.Combine(_temporary, Guid.NewGuid().ToString("N") + ".wav");
            File.WriteAllBytes(take.File, take.Wav);
        }
        string[] players = OperatingSystem.IsMacOS() ? ["afplay"]
            : _linuxPlayer is { } known ? [known]
            : ["pw-play", "paplay", "aplay"];
        foreach (var name in players)
        {
            try
            {
                var start = new ProcessStartInfo(name) { UseShellExecute = false };
                start.ArgumentList.Add(take.File);
                var process = Process.Start(start);
                if (process is null) continue;
                process.EnableRaisingEvents = true; // reaps the finished player
                process.Exited += (_, _) => process.Dispose();
                if (!OperatingSystem.IsMacOS()) _linuxPlayer = name;
                return;
            }
            catch (Win32Exception)
            {
                // Not installed: try the next one.
            }
        }
    }
}

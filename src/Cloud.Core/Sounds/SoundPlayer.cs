using System.Runtime.InteropServices;

namespace Cloud.Core.Sounds;

/// <summary>Plays the synthesized sounds through Windows. Silent on other systems.</summary>
public sealed class SoundPlayer
{
    private readonly string _settingsPath;
    private readonly string _cache;
    private readonly Dictionary<UiSound, long> _last = [];

    public SoundPlayer(string dataDirectory)
    {
        _settingsPath = Path.Combine(dataDirectory, "sounds.json");
        _cache = Path.Combine(dataDirectory, "sounds");
        Settings = SoundSettings.Load(_settingsPath);
    }

    public SoundSettings Settings { get; }

    public void Save() => Settings.Save(_settingsPath);

    public void Play(UiSound sound)
    {
        if (!Settings.Allows(sound)) return;
        var now = Environment.TickCount64;
        if (_last.TryGetValue(sound, out var last) && now - last < 60) return;
        _last[sound] = now;
        Output(sound, Settings.Theme);
    }

    /// <summary>For the Play buttons in settings: heard even with sounds switched off.</summary>
    public void Preview(SoundTheme theme) => Output(UiSound.Success, theme);

    public void Preview(UiSound sound) => Output(sound, Settings.Theme);

    private void Output(UiSound sound, SoundTheme theme)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            Directory.CreateDirectory(_cache);
            var file = Path.Combine(_cache, $"{theme}-{sound}-{Settings.Volume}.wav");
            if (!File.Exists(file)) File.WriteAllBytes(file, SoundSynth.Render(sound, theme, Settings.Volume));
            const uint async = 0x0001, noDefault = 0x0002, fromFile = 0x00020000;
            PlaySound(file, IntPtr.Zero, async | noDefault | fromFile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A sound is never worth an error.
        }
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool PlaySound(string file, IntPtr module, uint flags);
}

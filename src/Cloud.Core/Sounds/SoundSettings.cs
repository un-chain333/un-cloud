using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cloud.Core.Sounds;

public enum SoundCategory { Interface, Actions, Transfers }

public sealed class SoundSettings
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public bool Enabled { get; set; } = true;
    public SoundTheme Theme { get; set; } = SoundTheme.Crisp;
    public int Volume { get; set; } = 60;
    public bool Interface { get; set; } = true;
    public bool Actions { get; set; } = true;
    public bool Transfers { get; set; } = true;

    public static SoundCategory CategoryOf(UiSound sound) => sound switch
    {
        UiSound.Success or UiSound.Error or UiSound.Trash or UiSound.Drop
            or UiSound.Warning or UiSound.Copy or UiSound.Restore => SoundCategory.Actions,
        UiSound.Launch or UiSound.Download or UiSound.Attention
            or UiSound.Stop or UiSound.Synced => SoundCategory.Transfers,
        _ => SoundCategory.Interface,
    };

    public bool Allows(UiSound sound) => Enabled && Volume > 0 && CategoryOf(sound) switch
    {
        SoundCategory.Actions => Actions,
        SoundCategory.Transfers => Transfers,
        _ => Interface,
    };

    /// <summary>A missing or damaged file gives the defaults.</summary>
    public static SoundSettings Load(string path)
    {
        try
        {
            var loaded = JsonSerializer.Deserialize<SoundSettings>(File.ReadAllText(path), Options) ?? new();
            loaded.Volume = Math.Clamp(loaded.Volume, 0, 100);
            if (!Enum.IsDefined(loaded.Theme)) loaded.Theme = SoundTheme.Crisp;
            return loaded;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(this, Options));
        File.Move(path + ".tmp", path, overwrite: true);
    }
}

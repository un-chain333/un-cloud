using System.Text.Json;

namespace Cloud.Core.Devices;

/// <summary>
/// Temporary storage until the EF Core + SQLite repository can be built (needs NuGet).
/// Writes atomically, so a crash never leaves a half-written file.
/// </summary>
public sealed class JsonDeviceRepository(string path) : IDeviceRepository
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public IReadOnlyList<Device> Load() =>
        File.Exists(path) ? JsonSerializer.Deserialize<List<Device>>(File.ReadAllText(path), Options) ?? [] : [];

    public void Save(IReadOnlyList<Device> devices)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(devices, Options));
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(temporary, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(temporary, path, overwrite: true);
    }
}

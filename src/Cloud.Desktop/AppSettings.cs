using System.Text.Json;
using Microsoft.Win32;

namespace Cloud.Desktop;

/// <summary>Settings of the desktop window itself, saved in app.json next to the other data.</summary>
internal sealed class AppSettings
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "un-cloud";

    /// <summary>Closing the window leaves the app in the tray, so phones can still send files.</summary>
    public bool KeepRunning { get; set; } = true;

    /// <summary>The close button asks "tray or quit" until the user ticks "don't ask again".</summary>
    public bool AskOnClose { get; set; } = true;

    public bool StartWithWindows { get; set; }

    /// <summary>Size of the whole interface in percent: 80, 90, 100, 120, 125, 130 or 150.</summary>
    public int UiScale { get; set; } = 100;

    /// <summary>"Light", "Dark", "System" or "Custom".</summary>
    public string Theme { get; set; } = "Dark";

    /// <summary>The colors changed in the Custom theme, by name, as hex codes.</summary>
    public Dictionary<string, string> CustomColors { get; set; } = [];

    /// <summary>Device IP addresses sit behind an animated spoiler until clicked.</summary>
    public bool HideDeviceIps { get; set; }

    /// <summary>Raised after every save, so open views can follow a setting at once.</summary>
    public static event Action? Changed;

    public static AppSettings Current { get; } = Load();

    private static string FilePath => System.IO.Path.Combine(MainWindow.DataDirectory, "app.json");

    private static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(MainWindow.DataDirectory);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, FilePath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A setting is never worth an error.
        }
        ApplyAutostart();
        Changed?.Invoke();
    }

    /// <summary>Makes Windows start the app hidden at sign-in, or stops doing so.</summary>
    public void ApplyAutostart()
    {
        if (!OperatingSystem.IsWindows() || Environment.ProcessPath is not { } exe) return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key is null) return;
            if (StartWithWindows) key.SetValue(RunName, $"\"{exe}\" --background");
            else key.DeleteValue(RunName, throwOnMissingValue: false);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
        }
    }
}

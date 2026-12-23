using System.Runtime.InteropServices;

namespace Cloud.Desktop;

/// <summary>Name, version and system, as shown in the settings and in About.</summary>
internal static class AppInfo
{
    public const string Repository = "https://github.com/un-chain333/un-cloud";

    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    public static string System { get; } =
        (OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : "Linux") + " " +
        RuntimeInformation.OSArchitecture switch
        {
            Architecture.X64 => "x86_64",
            Architecture.Arm64 => "arm64",
            var other => other.ToString().ToLowerInvariant(),
        };

    public static string Line => $"un_cloud v{Version} · {System}";
}

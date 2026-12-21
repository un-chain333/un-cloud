using Avalonia;

namespace Cloud.Desktop;

internal static class Program
{
    private const string InstanceName = @"Local\un-cloud-instance";
    private const string ShowName = @"Local\un-cloud-show";

    /// <summary>Started by Windows at sign-in: stay hidden in the tray.</summary>
    public static bool Background { get; private set; }

    /// <summary>Raised when a second copy was started and asked this one to show itself.</summary>
    public static event Action? ShowRequested;

    [STAThread]
    public static void Main(string[] args)
    {
        Background = args.Contains("--background");

        // One copy only: the server owns the port, and a hidden copy must not be started twice.
        using var instance = new Mutex(initiallyOwned: true, InstanceName, out var first);
        if (!first)
        {
            try { EventWaitHandle.OpenExisting(ShowName).Set(); }
            catch (Exception e) when (e is WaitHandleCannotBeOpenedException or UnauthorizedAccessException) { }
            return;
        }

        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, ShowName);
        new Thread(() =>
        {
            while (show.WaitOne()) ShowRequested?.Invoke();
        }) { IsBackground = true }.Start();

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}

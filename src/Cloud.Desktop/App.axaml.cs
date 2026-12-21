using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace Cloud.Desktop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            AddTrayIcon(desktop, window);
            Program.ShowRequested += () => Dispatcher.UIThread.Post(window.Reveal);
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void AddTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, MainWindow window)
    {
        var open = new NativeMenuItem("Open un-cloud");
        open.Click += (_, _) => window.Reveal();
        var qr = new NativeMenuItem("Open on phone (QR)");
        qr.Click += (_, _) => { window.Reveal(); window.ShowOpenQr(); };
        var quit = new NativeMenuItem("Quit");
        quit.Click += (_, _) => window.Quit();
        var menu = new NativeMenu();
        menu.Add(open);
        menu.Add(qr);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(quit);

        var tray = new TrayIcon { Icon = window.Icon, ToolTipText = "un-cloud", Menu = menu };
        tray.Clicked += (_, _) => window.Reveal();
        TrayIcon.SetIcons(this, new TrayIcons { tray });
        // Without this the icon stays in the tray until the mouse passes over it.
        desktop.Exit += (_, _) => tray.Dispose();
    }
}

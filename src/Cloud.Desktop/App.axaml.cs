using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cloud.Core.Sounds;

namespace Cloud.Desktop;

public partial class App : Application
{
    /// <summary>The one player of the app; its settings live in sounds.json.</summary>
    public static SoundPlayer Sounds { get; } = new(MainWindow.DataDirectory);

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        Skin.Apply();
        if (PlatformSettings is { } platform)
            platform.ColorValuesChanged += (_, _) => Dispatcher.UIThread.Post(Skin.Apply);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            HookSounds();
            var window = new MainWindow();
            desktop.MainWindow = window;
            AddTrayIcon(desktop, window);
            Program.ShowRequested += () => Dispatcher.UIThread.Post(window.Reveal);
        }
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>
    /// Sounds for every window and popup. A button ticks as the pointer goes down; a switch sounds on
    /// the click, when it already holds its new state; a click that came from the keyboard ticks then.
    /// </summary>
    private static void HookSounds()
    {
        // The control the pointer went down on, so that its click does not tick a second time.
        Control? pressed = null;

        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((top, e) =>
        {
            if (!e.GetCurrentPoint(top).Properties.IsLeftButtonPressed) return;
            pressed = Pressable(e.Source);
            if (pressed is not (null or ToggleButton)) Sounds.Play(UiSound.Tap);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>((_, _) => pressed = null,
            RoutingStrategies.Tunnel, handledEventsToo: true);

        void Clicked(TopLevel top, RoutedEventArgs e)
        {
            if (e.Source is ToggleButton toggle)
                Sounds.Play(toggle.IsChecked == true ? UiSound.ToggleOn : UiSound.ToggleOff);
            else if (e.Source is Control control and not RepeatButton && control != pressed)
                Sounds.Play(UiSound.Tap);
        }
        Button.ClickEvent.AddClassHandler<TopLevel>(Clicked, RoutingStrategies.Bubble, handledEventsToo: true);
        MenuItem.ClickEvent.AddClassHandler<TopLevel>(Clicked, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>The closest thing under the pointer that reacts to a press, if it is enabled.</summary>
    private static Control? Pressable(object? source)
    {
        if (source is not Visual visual) return null;
        foreach (var control in visual.GetSelfAndVisualAncestors().OfType<Control>())
        {
            // Sliders and scroll bars are made of repeat buttons; they stay quiet.
            if (control is RepeatButton) return null;
            if (control is Button or MenuItem or ListBoxItem || control.Classes.Contains("pressable"))
                return control.IsEffectivelyEnabled ? control : null;
        }
        return null;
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

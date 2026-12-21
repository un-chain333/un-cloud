using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Cloud.Core.Files;
using Cloud.Core.Sounds;

namespace Cloud.Desktop;

/// <summary>The settings page: tabs and one card per section. Changes apply at once.</summary>
internal sealed class SettingsView : DockPanel
{
    private const string Speaker = "M11 5L6 9H3v6h3l5 4z M16 9a4 4 0 0 1 0 6 M19 6a8 8 0 0 1 0 12";
    private const string Folder = "M3 6a2 2 0 0 1 2-2h4l2 3h8a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z";
    private const string Bars = "M5 20v-6 M10 20V5 M15 20v-9 M20 20v-4";
    private const string Sparkle = "M12 3l1.9 5.1L19 10l-5.1 1.9L12 17l-1.9-5.1L5 10l5.1-1.9z M19 16l.7 1.8 1.8.7-1.8.7L19 21l-.7-1.8-1.8-.7 1.8-.7z";
    private const string EyeOff = "M3 3l18 18 M10.6 10.6a2 2 0 0 0 2.8 2.8 M9.9 5.1A10 10 0 0 1 12 5c6 0 10 7 10 7a17 17 0 0 1-3.2 4 M6.6 6.6A17 17 0 0 0 2 12s4 7 10 7a9.7 9.7 0 0 0 4-.9";
    private const string Power = "M12 2v10 M18.4 6.6a9 9 0 1 1-12.8 0";
    private const string Triangle = "M7 5l11 7-11 7z";

    private readonly MainWindow _window;
    private readonly SoundPlayer _sounds;
    private readonly StackPanel _tabs = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 4,
        HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, 8),
    };
    private readonly StackPanel _page = new() { MaxWidth = 896, Spacing = 12, Margin = new Thickness(16, 8, 16, 32) };

    public SettingsView(MainWindow window, SoundPlayer sounds, FilesView? files, FileStorage? storage)
    {
        _window = window;
        _sounds = sounds;
        SetDock(_tabs, Dock.Top);
        Children.Add(_tabs);
        Children.Add(new ScrollViewer { Content = _page });

        // A new section is one more call here.
        AddAppearance();
        AddSounds();
        AddBackground();
        AddPrivacy();
        if (files is not null && storage is not null) AddStorage(files, storage);
    }

    private void AddSounds()
    {
        var settings = _sounds.Settings;

        var percent = Ui.Text($"{settings.Volume}%", muted: true);
        percent.Width = 36;
        percent.TextAlignment = TextAlignment.Right;
        var volume = new Slider { Minimum = 0, Maximum = 100, Value = settings.Volume, Width = 180 };
        volume.PropertyChanged += (_, e) =>
        {
            if (e.Property != RangeBase.ValueProperty) return;
            settings.Volume = (int)Math.Round(volume.Value);
            percent.Text = $"{settings.Volume}%";
            _sounds.Save();
        };

        Control Category(string title, string description, UiSound sample, bool value, Action<bool> set) =>
            Row(title, description, Play(Triangle, () => _sounds.Preview(sample)), Switch(value, set));

        AddSection("Sounds", Speaker,
            Row("Interface sounds", "Master switch for everything Cloud plays.",
                Switch(settings.Enabled, v => settings.Enabled = v)),
            Row("Volume", "How loud the sounds are.", volume, percent),
            Packs(),
            Category("Interface", "Buttons, switches and windows.", UiSound.Tap,
                settings.Interface, v => settings.Interface = v),
            Category("Results", "Adding and deleting files, success and errors.", UiSound.Success,
                settings.Actions, v => settings.Actions = v),
            Category("Events", "Transfer start, files from a phone, new devices.", UiSound.Download,
                settings.Transfers, v => settings.Transfers = v));
    }

    private Control Packs()
    {
        var cards = new List<(SoundTheme Theme, Border Card)>();
        void Mark()
        {
            foreach (var (theme, card) in cards)
            {
                var chosen = theme == _sounds.Settings.Theme;
                card.BorderBrush = Brush.Parse(chosen ? "#B3FFFFFF" : "#00FFFFFF");
                card.Background = Brush.Parse(chosen ? "#14FFFFFF" : "#05FFFFFF");
            }
        }

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*") };
        foreach (var theme in Enum.GetValues<SoundTheme>())
        {
            var description = theme switch
            {
                SoundTheme.Soft => "Warm and round.",
                SoundTheme.Crisp => "Short, bright and clear.",
                _ => "Square waves, like an old game console.",
            };
            var play = Play(Bars, () => _sounds.Preview(theme));
            play.VerticalAlignment = VerticalAlignment.Top;
            var text = new StackPanel { Spacing = 4 };
            text.Children.AddRange([Title(theme.ToString()), Ui.Paragraph(description)]);
            var content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(play, 1);
            content.Children.AddRange([text, play]);
            var card = new Border
            {
                Child = content,
                Padding = new Thickness(12),
                MinHeight = 80,
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(2),
                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            };
            card.PointerPressed += (_, _) =>
            {
                _sounds.Settings.Theme = theme;
                _sounds.Save();
                Mark();
                _window.Audition(() => _sounds.Preview(theme));
            };
            Grid.SetColumn(card, cards.Count * 2);
            grid.Children.Add(card);
            cards.Add((theme, card));
        }
        Mark();

        var panel = new StackPanel { Spacing = 10, Margin = new Thickness(16, 14) };
        panel.Children.AddRange([Title("Sound pack"), grid]);
        return panel;
    }

    private void AddAppearance()
    {
        var app = AppSettings.Current;
        AddSection("Appearance", Sparkle,
            Row("Liquid Glass",
                "Translucent glass panels over a blurred window and soft moving light. Applies at once.",
                Switch(app.GlassMode, v => { app.GlassMode = v; app.Save(); })));
    }

    private void AddPrivacy()
    {
        var app = AppSettings.Current;
        AddSection("Privacy", EyeOff,
            Row("Hide device IP addresses",
                "Shows an animated spoiler instead of the address in the device list. Click an address to see it for 5 seconds.",
                Switch(app.HideDeviceIps, v => { app.HideDeviceIps = v; app.Save(); })));
    }

    private void AddBackground()
    {
        var app = AppSettings.Current;
        AddSection("Background", Power,
            Row("Ask when closing the window", "Offers to minimize to the tray or quit.",
                Switch(app.AskOnClose, v => { app.AskOnClose = v; app.Save(); })),
            Row("Keep running when the window is closed",
                "Used when it does not ask. un-cloud stays in the notification area, so phones can send files and texts; quit from its menu there.",
                Switch(app.KeepRunning, v => { app.KeepRunning = v; app.Save(); })),
            Row("Start with Windows", "Starts hidden when you sign in.",
                Switch(app.StartWithWindows, v => { app.StartWithWindows = v; app.Save(); })));
    }

    private void AddStorage(FilesView files, FileStorage storage)
    {
        var path = Ui.Paragraph(storage.Root);
        var open = Ui.Button("Open", () =>
        {
            if (Directory.Exists(storage.Root))
                Process.Start(new ProcessStartInfo(storage.Root) { UseShellExecute = true });
        });
        var change = Ui.Button("Change...", async () =>
        {
            await files.ChooseRoot();
            path.Text = storage.Root;
        });
        AddSection("Storage", Folder, Row("Storage folder", path, open, change));
    }

    private void AddSection(string title, string icon, params Control[] rows)
    {
        var badge = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(8),
            Background = Brush.Parse("#14FFFFFF"),
            Child = Ui.Icon(icon, color: "#A0A0A0"),
        };
        var name = Title(title);
        name.FontSize = 14;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 8, 0, 0) };
        header.Children.AddRange([badge, name]);

        var list = new StackPanel();
        foreach (var row in rows)
        {
            if (list.Children.Count > 0)
                list.Children.Add(new Border { Height = 1, Background = Brush.Parse("#0FFFFFFF") });
            list.Children.Add(row);
        }
        _page.Children.Add(header);
        _page.Children.Add(new Border { Classes = { "card" }, CornerRadius = new CornerRadius(10), Child = list });

        var tab = Ui.Button(title, header.BringIntoView);
        _tabs.Children.Add(tab);
    }

    private static TextBlock Title(string text)
    {
        var block = Ui.Text(text, size: 13);
        block.FontWeight = FontWeight.Medium;
        return block;
    }

    private static Control Row(string title, string description, params Control[] controls) =>
        Row(title, Ui.Paragraph(description), controls);

    private static Control Row(string title, TextBlock description, params Control[] controls)
    {
        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        text.Children.AddRange([Title(title), description]);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        right.Children.AddRange(controls);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,Auto"), Margin = new Thickness(16, 12) };
        Grid.SetColumn(right, 2);
        row.Children.AddRange([text, right]);
        return row;
    }

    private Control Switch(bool value, Action<bool> set)
    {
        var toggle = new ToggleButton { IsChecked = value };
        toggle.Classes.Add("switch");
        toggle.IsCheckedChanged += (_, _) =>
        {
            set(toggle.IsChecked == true);
            _sounds.Save();
        };
        return toggle;
    }

    private Button Play(string icon, Action play)
    {
        var button = new Button { Content = Ui.Icon(icon, color: "#A0A0A0") };
        button.Classes.Add("ghost");
        button.Click += (_, _) => _window.Audition(play);
        return button;
    }
}

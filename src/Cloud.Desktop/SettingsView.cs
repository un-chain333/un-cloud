// Layout after Donut Browser (components/settings-dialog.tsx), (C) 2025 zhom, AGPL-3.0.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Cloud.Core.Files;
using Cloud.Core.Sounds;

namespace Cloud.Desktop;

/// <summary>The settings page: search, section chips and one card per section. Changes apply at once.</summary>
internal sealed class SettingsView : DockPanel
{
    private const string Speaker = "M11 5L6 9H3v6h3l5 4z M16 9a4 4 0 0 1 0 6 M19 6a8 8 0 0 1 0 12";
    private const string Folder = "M3 6a2 2 0 0 1 2-2h4l2 3h8a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z";
    private const string Bars = "M5 20v-6 M10 20V5 M15 20v-9 M20 20v-4";
    private const string Sparkle = "M12 3l1.9 5.1L19 10l-5.1 1.9L12 17l-1.9-5.1L5 10l5.1-1.9z M19 16l.7 1.8 1.8.7-1.8.7L19 21l-.7-1.8-1.8-.7 1.8-.7z";
    private const string EyeOff = "M3 3l18 18 M10.6 10.6a2 2 0 0 0 2.8 2.8 M9.9 5.1A10 10 0 0 1 12 5c6 0 10 7 10 7a17 17 0 0 1-3.2 4 M6.6 6.6A17 17 0 0 0 2 12s4 7 10 7a9.7 9.7 0 0 0 4-.9";
    private const string Power = "M12 2v10 M18.4 6.6a9 9 0 1 1-12.8 0";
    private const string Triangle = "M7 5l11 7-11 7z";

    private sealed record Section(string Title, string Icon, Control Root, Button Chip, Border Badge, List<Border> Rows);

    private readonly SoundPlayer _sounds;
    private readonly List<Section> _sections = [];
    private readonly TextBox _search = new() { Height = 32, PlaceholderText = "Search settings" };
    private readonly WrapPanel _chips = new();
    private readonly StackPanel _page = new() { MaxWidth = 896, Spacing = 32, Margin = new Thickness(16, 16, 16, 24) };
    private readonly ScrollViewer _scroll = new();
    private readonly StackPanel _nothing;
    private readonly Control _version;
    private Section? _active;

    public SettingsView(SoundPlayer sounds, FilesView? files, FileStorage? storage)
    {
        _sounds = sounds;

        _search.Classes.Add("soft");
        _search.InnerLeftContent = new Border { Padding = new Thickness(10, 0, 0, 0), Child = Ui.Icon(Ui.Search, color: "#A0A0A0") };
        _search.TextChanged += (_, _) => Filter();
        _search.KeyDown += (_, e) =>
        {
            // Escape empties the filter before anything else gets the key.
            if (e.Key != Key.Escape || string.IsNullOrEmpty(_search.Text)) return;
            _search.Text = "";
            e.Handled = true;
        };
        var head = new StackPanel { MaxWidth = 896, Spacing = 8, Margin = new Thickness(16, 12, 16, 0) };
        head.Children.AddRange([_search, _chips]);
        SetDock(head, Dock.Top);
        Children.Add(head);

        _scroll.Content = _page;
        _scroll.ScrollChanged += (_, _) => SyncActive();
        Children.Add(_scroll);

        // A new section is one more call here.
        AddAppearance();
        AddSounds();
        AddBackground();
        AddPrivacy();
        if (files is not null && storage is not null) AddStorage(files, storage);

        _nothing = new StackPanel { Spacing = 8, Margin = new Thickness(0, 40), IsVisible = false, HorizontalAlignment = HorizontalAlignment.Center };
        var magnifier = Ui.Icon(Ui.Search, 20, "#A0A0A0");
        magnifier.HorizontalAlignment = HorizontalAlignment.Center;
        _nothing.Children.AddRange([magnifier, Ui.Text("No results", muted: true, size: 13)]);
        _version = Version();
        _page.Children.AddRange([_nothing, _version]);

        if (_sections.Count > 0) Activate(_sections[0]);
    }

    private Control Version()
    {
        var copy = new Button { Content = Ui.Icon(Ui.Copy, 12, "#A0A0A0"), Width = 24, MinWidth = 24, Height = 24 };
        copy.Classes.Add("quiet");
        copy.Padding = new Thickness(0);
        ToolTip.SetTip(copy, "Copy");
        copy.Click += async (_, _) =>
        {
            _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(AppInfo.Line);
            _sounds.Play(UiSound.Copy);
            copy.Content = Ui.Icon(Ui.Check, 12, "#61C554");
            await Task.Delay(1500);
            copy.Content = Ui.Icon(Ui.Copy, 12, "#A0A0A0");
        };
        var text = Ui.Text(AppInfo.Line, muted: true);
        text.FontFamily = Ui.Mono;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(4, -12, 4, 0) };
        line.Children.AddRange([text, copy]);
        return line;
    }

    // ---- Search and navigation ----

    private void Filter()
    {
        var needle = _search.Text?.Trim() ?? "";
        var any = false;
        foreach (var section in _sections)
        {
            var whole = needle.Length == 0 || section.Title.Contains(needle, StringComparison.OrdinalIgnoreCase);
            var first = true;
            foreach (var row in section.Rows)
            {
                row.IsVisible = whole || ((string)row.Child!.Tag!).Contains(needle, StringComparison.OrdinalIgnoreCase);
                if (!row.IsVisible) continue;
                row.BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0);
                first = false;
            }
            section.Root.IsVisible = !first;
            section.Chip.Opacity = first ? 0.4 : 1;
            any |= !first;
        }
        _nothing.IsVisible = !any;
        _version.IsVisible = needle.Length == 0;
        _scroll.Offset = default;
    }

    private void Jump(Section section)
    {
        if (section.Root.TranslatePoint(default, _page) is { } point)
            _scroll.Offset = new Vector(0, Math.Max(0, point.Y));
        Activate(section);
    }

    /// <summary>Lights up the section that is at the top of the view.</summary>
    private void SyncActive()
    {
        var shown = _sections.Where(s => s.Root.IsVisible).ToList();
        if (shown.Count == 0) return;
        var offset = _scroll.Offset.Y;
        var atEnd = offset > 0 && offset >= _scroll.Extent.Height - _scroll.Viewport.Height - 1;
        var current = atEnd
            ? shown[^1]
            : shown.LastOrDefault(s => s.Root.TranslatePoint(default, _page) is { } p && p.Y <= offset + 32) ?? shown[0];
        Activate(current);
    }

    private void Activate(Section section)
    {
        if (_active == section) return;
        _active = section;
        foreach (var other in _sections)
        {
            var on = other == section;
            other.Chip.Classes.Set("on", on);
            other.Badge.Background = on ? Skin.Brush("Primary8") : Skin.Veil(0x14);
            other.Badge.Child = Ui.Icon(other.Icon, color: on ? "#FFFFFF" : "#A0A0A0");
        }
    }

    // ---- Sections ----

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
                card.BorderBrush = chosen ? Skin.Brush("Ring") : Skin.Veil(0x00);
                card.Background = chosen ? Skin.Brush("Primary8") : Skin.Veil(0x0D);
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
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(2),
                Cursor = new Cursor(StandardCursorType.Hand),
            };
            card.PointerPressed += (_, _) =>
            {
                _sounds.Settings.Theme = theme;
                _sounds.Save();
                Mark();
                _sounds.Preview(theme);
            };
            Grid.SetColumn(card, cards.Count * 2);
            grid.Children.Add(card);
            cards.Add((theme, card));
        }
        Mark();

        var panel = new StackPanel { Spacing = 10, Margin = new Thickness(16, 14) };
        panel.Children.AddRange([Title("Sound pack"), grid]);
        panel.Tag = "Sound pack soft crisp retro";
        return panel;
    }

    private void AddAppearance()
    {
        var app = AppSettings.Current;
        var chips = new List<(int Percent, Button Button)>();

        void Mark()
        {
            foreach (var (percent, button) in chips) button.Classes.Set("on", percent == app.UiScale);
        }

        var scales = new WrapPanel();
        foreach (var percent in new[] { 80, 90, 100, 120, 125, 130, 150 })
        {
            var button = Ui.Button(percent + "%", () =>
            {
                app.UiScale = percent;
                app.Save();
                Mark();
            }, "choice");
            button.Padding = new Thickness(12, 6);
            button.FontSize = 13;
            button.FontWeight = FontWeight.Medium;
            button.Margin = new Thickness(0, 0, 6, 0);
            chips.Add((percent, button));
            scales.Children.Add(button);
        }
        Mark();

        var theme = new ThemePicker { Tag = "Theme light dark system custom colors preset" };
        var scale = new StackPanel { Spacing = 10, Margin = new Thickness(16, 14), Tag = "Interface size scale zoom" };
        var head = new StackPanel { Spacing = 2 };
        head.Children.AddRange([Title("Interface size"), Ui.Paragraph("Makes everything smaller or bigger. Applies at once.")]);
        scale.Children.AddRange([head, scales]);

        AddSection("Appearance", Sparkle, theme, scale);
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
        }, "soft");
        var change = Ui.Button("Change...", async () =>
        {
            await files.ChooseRoot();
            path.Text = storage.Root;
        }, "soft");
        AddSection("Storage", Folder, Row("Storage folder", path, open, change));
    }

    /// <summary>Every row carries in its Tag the words the search looks through.</summary>
    private void AddSection(string title, string icon, params Control[] rows)
    {
        var badge = Ui.Tile(Ui.Icon(icon, color: "#A0A0A0"), 28, 8);
        var name = Title(title);
        name.FontWeight = FontWeight.SemiBold;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        header.Children.AddRange([badge, name]);

        var list = new StackPanel();
        var wrapped = new List<Border>();
        foreach (var row in rows)
        {
            var line = new Border
            {
                Child = row,
                BorderBrush = Skin.Veil(0x14),
                BorderThickness = new Thickness(0, wrapped.Count == 0 ? 0 : 1, 0, 0),
            };
            wrapped.Add(line);
            list.Children.Add(line);
        }
        var root = new StackPanel { Spacing = 12 };
        root.Children.AddRange([header, new Border { Background = Skin.Veil(0x0D), CornerRadius = new CornerRadius(12), Child = list }]);
        _page.Children.Add(root);

        var chip = new Button { Content = title, Height = 26, Margin = new Thickness(0, 0, 4, 0) };
        chip.Classes.Add("chip");
        var section = new Section(title, icon, root, chip, badge, wrapped);
        chip.Click += (_, _) => Jump(section);
        _chips.Children.Add(chip);
        _sections.Add(section);
    }

    private static TextBlock Title(string text)
    {
        var block = Ui.Text(text, size: 14);
        block.FontWeight = FontWeight.Medium;
        return block;
    }

    private static Control Row(string title, string description, params Control[] controls) =>
        Row(title, Ui.Paragraph(description), controls);

    private static Control Row(string title, TextBlock description, params Control[] controls)
    {
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.AddRange([Title(title), description]);
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        right.Children.AddRange(controls);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,24,Auto"), Margin = new Thickness(16, 14) };
        Grid.SetColumn(right, 2);
        row.Children.AddRange([text, right]);
        row.Tag = title + " " + description.Text;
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
        button.Click += (_, _) => play();
        return button;
    }
}

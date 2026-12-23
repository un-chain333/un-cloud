// Layout after Donut Browser (components/settings/theme-settings.tsx), (C) 2025 zhom, AGPL-3.0.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Cloud.Desktop;

/// <summary>The Theme block of the settings: preview cards, ready-made palettes and custom colors.</summary>
internal sealed class ThemePicker : StackPanel
{
    private const string Sun = "M16 12a4 4 0 1 1-8 0 4 4 0 0 1 8 0z M12 2v2 M12 20v2 M4.9 4.9l1.4 1.4 M17.7 17.7l1.4 1.4 M2 12h2 M20 12h2 M4.9 19.1l1.4-1.4 M17.7 6.3l1.4-1.4";
    private const string Moon = "M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9z";
    private const string Palette = "M12 2a10 10 0 1 0 0 20c1 0 1.7-.8 1.7-1.7 0-.9-.7-1.3-.7-2.1 0-1 .8-1.7 1.7-1.7H17a5 5 0 0 0 5-5c0-5.200-4.5-9.5-10-9.5z M7.5 11.5h.01 M10.5 7.5h.01 M15 7.5h.01";
    private const string Pipette = "M2 22l1-4 9-9 3 3-9 9z M14 6l4 4 M17 3a2.1 2.1 0 0 1 3 3l-3 3-3-3z";

    public ThemePicker() => Build();

    /// <summary>Draws the whole block again; the previews and marks follow the chosen theme.</summary>
    private void Build()
    {
        Children.Clear();

        var modes = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*,8,*,8,*") };
        var split = new Panel();
        var dark = Preview(Default(light: false));
        dark.Clip = Geometry.Parse("M 99,0 L 160,0 L 160,100 L 61,100 Z");
        split.Children.AddRange([Preview(Default(light: true)), dark]);

        var cards = new (string Mode, string Icon, Control Preview)[]
        {
            ("Light", Sun, Preview(Default(light: true))),
            ("Dark", Moon, Preview(Default(light: false))),
            ("System", Ui.Monitor, split),
            ("Custom", Palette, Preview(Custom)),
        };
        for (var i = 0; i < cards.Length; i++)
        {
            var (mode, icon, preview) = cards[i];
            var card = Card(preview, icon, mode, AppSettings.Current.Theme == mode, () => Choose(mode));
            Grid.SetColumn(card, i * 2);
            modes.Children.Add(card);
        }
        Children.Add(Block("Theme", "Choose a theme, or follow your system settings.", modes));

        if (AppSettings.Current.Theme != "Custom") return;
        Children.Add(Line());
        Children.Add(Block("Theme preset", null, Presets()));
        Children.Add(Line());

        var tiles = new WrapPanel();
        foreach (var entry in Skin.Entries) tiles.Children.Add(Tile(entry));
        Children.Add(Block("Custom colors", null, tiles));
    }

    private void Choose(string mode)
    {
        AppSettings.Current.Theme = mode;
        AppSettings.Current.Save();
        Skin.Apply();
        Build();
    }

    private Control Presets()
    {
        var gallery = new WrapPanel();
        var matched = false;
        void Add(Control card)
        {
            card.Width = 128;
            card.Margin = new Thickness(0, 0, 6, 6);
            gallery.Children.Add(card);
        }

        foreach (var preset in ThemePresets.All)
        {
            var on = Skin.Entries.All(e => Skin.ColorOf(e) == Color.Parse(preset.Colors[e.Key]));
            matched |= on;
            Add(Card(Preview(key => Color.Parse(preset.Colors[key])), null, preset.Name, on, () =>
            {
                AppSettings.Current.CustomColors = new(preset.Colors);
                AppSettings.Current.Save();
                Skin.Apply();
                Build();
            }));
        }
        Add(Card(Preview(Custom), Pipette, "Your own", !matched, () => { }));
        return gallery;
    }

    private static Button Card(Control preview, string? icon, string name, bool on, Action click)
    {
        var caption = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(4, 0) };
        if (icon is not null) caption.Children.Add(Ui.Icon(icon, 13, on ? "#FFFFFF" : "#A0A0A0"));
        var text = Ui.Text(name);
        text.FontWeight = FontWeight.Medium;
        text.Foreground = Skin.Brush(on ? "Foreground" : "MutedFg");
        caption.Children.Add(text);

        var content = new StackPanel { Spacing = 8 };
        content.Children.AddRange([new Viewbox { Child = preview }, caption]);
        var card = new Button { Content = content };
        card.Classes.Add("choice");
        card.Classes.Set("on", on);
        card.Click += (_, _) => click();
        return card;
    }

    private static Func<string, Color> Default(bool light) => key =>
    {
        var entry = Skin.Entries.First(e => e.Key == key);
        return Color.Parse(light ? entry.Light : entry.Dark);
    };

    private static Color Custom(string key) =>
        AppSettings.Current.CustomColors.TryGetValue(key, out var own) && Color.TryParse(own, out var color)
            ? color
            : Default(light: false)(key);

    /// <summary>A small drawing of the app in one palette: the rail, a header and a few rows.</summary>
    private static Control Preview(Func<string, Color> color)
    {
        IBrush Fill(string key, byte alpha = 255)
        {
            var c = color(key);
            return new SolidColorBrush(alpha == 255 ? c : Color.FromArgb(alpha, c.R, c.G, c.B));
        }

        var canvas = new Canvas { Width = 160, Height = 100, Background = Fill("Background") };
        void Box(double x, double y, double width, double height, IBrush fill, double radius)
        {
            var box = new Border { Width = width, Height = height, Background = fill, CornerRadius = new CornerRadius(radius) };
            Canvas.SetLeft(box, x);
            Canvas.SetTop(box, y);
            canvas.Children.Add(box);
        }

        Box(0, 0, 27, 100, Fill("Foreground", 0x0D), 0);
        Box(11, 14, 6, 6, Fill("Primary"), 3);
        foreach (var y in new[] { 34, 52, 70 }) Box(11, y, 5, 5, Fill("Foreground", 0x40), 2.5);
        Box(36, 11, 46, 6, Fill("Foreground", 0xCC), 3);
        Box(123, 9, 28, 10, Fill("Primary"), 3);
        for (var i = 0; i < 3; i++)
        {
            var y = 28 + i * 21;
            var row = new Border
            {
                Width = 115,
                Height = 16,
                Background = Fill("Card"),
                BorderBrush = Fill("Border"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
            };
            Canvas.SetLeft(row, 36);
            Canvas.SetTop(row, y);
            canvas.Children.Add(row);
            Box(42, y + 5, 6, 6, Fill(i == 1 ? "Warning" : "Success"), 3);
            Box(54, y + 6, 56 - i * 8, 4, Fill("Foreground", 0x73), 2);
            Box(130, y + 6, 14, 4, Fill("MutedFg", 0x66), 2);
        }
        return new Border
        {
            Width = 160,
            Height = 100,
            Child = canvas,
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
        };
    }

    private static Control Block(string title, string? description, Control content)
    {
        var block = new StackPanel { Spacing = 10, Margin = new Thickness(16, 14) };
        var name = Ui.Text(title, size: 14);
        name.FontWeight = FontWeight.Medium;
        var head = new StackPanel { Spacing = 2 };
        head.Children.Add(name);
        if (description is not null) head.Children.Add(Ui.Paragraph(description));
        block.Children.AddRange([head, content]);
        return block;
    }

    private static Border Line() => new() { Height = 1, Background = Skin.Veil(0x14) };

    /// <summary>One color: a swatch with its name; pressing it opens the editor.</summary>
    private Control Tile(Skin.Entry entry)
    {
        var color = Skin.ColorOf(entry);
        var swatch = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            BorderBrush = Skin.Veil(0x26),
            Background = new SolidColorBrush(color),
        };
        var code = Ui.Text(Hex(color), muted: true, size: 11);
        code.FontFamily = Ui.Mono;
        var name = Ui.Text(entry.Title);
        name.FontWeight = FontWeight.Medium;
        var text = new StackPanel { Width = 100 };
        text.Children.AddRange([name, code]);
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.AddRange([swatch, text]);
        var tile = new Button { Content = content, Width = 148, Margin = new Thickness(0, 0, 6, 6) };
        tile.Classes.Add("tile");

        var input = new TextBox { Text = Hex(color), Width = 200, PlaceholderText = "#RRGGBB", FontFamily = Ui.Mono };
        input.Classes.Add("soft");
        var sliders = new[] { color.R, color.G, color.B }
            .Select(v => new Slider { Minimum = 0, Maximum = 255, Value = v, Width = 200 })
            .ToArray();
        var syncing = false;
        var changed = false;

        void Set(Color value, bool fromSliders)
        {
            syncing = true;
            changed = true;
            AppSettings.Current.CustomColors[entry.Key] = Hex(value);
            AppSettings.Current.Save();
            Skin.Apply();
            swatch.Background = new SolidColorBrush(value);
            code.Text = Hex(value);
            if (fromSliders) input.Text = Hex(value);
            else
            {
                sliders[0].Value = value.R;
                sliders[1].Value = value.G;
                sliders[2].Value = value.B;
            }
            syncing = false;
        }

        foreach (var slider in sliders)
            slider.PropertyChanged += (_, e) =>
            {
                if (syncing || e.Property != RangeBase.ValueProperty) return;
                var alpha = Skin.ColorOf(entry).A;
                Set(Color.FromArgb(alpha, (byte)sliders[0].Value, (byte)sliders[1].Value, (byte)sliders[2].Value), fromSliders: true);
            };
        input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Color.TryParse(input.Text?.Trim() ?? "", out var typed)) Set(typed, fromSliders: false);
        };

        var editor = new StackPanel { Spacing = 4, Width = 220 };
        editor.Children.AddRange([Ui.Text(entry.Title), Ui.Paragraph("Type a hex code and press Enter, or move the red, green and blue sliders."), input]);
        editor.Children.AddRange(sliders);
        var flyout = new Flyout { Content = editor };
        // The previews and the chosen preset catch up once the editor is closed.
        flyout.Closed += (_, _) => { if (changed) Build(); };
        tile.Flyout = flyout;
        return tile;
    }

    private static string Hex(Color c) => c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
}

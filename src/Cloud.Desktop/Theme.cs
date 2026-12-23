using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;

namespace Cloud.Desktop;

/// <summary>
/// The colors of the whole interface. Every color is one shared brush that is recolored when the
/// theme changes, so everything already on screen follows at once.
/// </summary>
internal static class Skin
{
    public sealed record Entry(string Key, string Title, string Light, string Dark);

    /// <summary>The colors the user can set in the Custom theme.</summary>
    public static readonly Entry[] Entries =
    [
        new("Background", "Background", "#FFFFFF", "#070707"),
        new("Foreground", "Foreground", "#09090B", "#FFFFFF"),
        new("Card", "Card", "#FFFFFF", "#0E0E0E"),
        new("CardFg", "Card FG", "#09090B", "#E4E4E4"),
        new("Popover", "Popover", "#FFFFFF", "#0E0E0E"),
        new("PopoverFg", "Popover FG", "#09090B", "#E4E4E4"),
        new("Primary", "Primary", "#18181B", "#FFFFFF"),
        new("PrimaryFg", "Primary FG", "#FAFAFA", "#070707"),
        new("Secondary", "Secondary", "#F4F4F5", "#161616"),
        new("SecondaryFg", "Secondary FG", "#18181B", "#E4E4E4"),
        new("Muted", "Muted", "#F4F4F5", "#161616"),
        new("MutedFg", "Muted FG", "#71717B", "#A0A0A0"),
        new("Accent", "Accent", "#F4F4F5", "#1F1F1F"),
        new("AccentFg", "Accent FG", "#18181B", "#FFFFFF"),
        new("Destructive", "Destructive", "#E7000B", "#EC6A5E"),
        new("DestructiveFg", "Destructive FG", "#FAFAFA", "#070707"),
        new("Success", "Success", "#009D1E", "#61C554"),
        new("Warning", "Warning", "#E49E22", "#F4BE4F"),
        new("Border", "Border", "#E4E4E7", "#0FFFFFFF"),
    ];

    private static readonly Dictionary<string, SolidColorBrush> Brushes = [];
    private static readonly Dictionary<byte, SolidColorBrush> Veils = [];

    /// <summary>The shared brush of a color; its key in XAML is "Un." and the name.</summary>
    public static SolidColorBrush Brush(string key)
    {
        if (!Brushes.TryGetValue(key, out var brush)) Brushes[key] = brush = new SolidColorBrush();
        return brush;
    }

    /// <summary>A see-through layer of the text color: white on dark themes, black on light ones.</summary>
    public static SolidColorBrush Veil(byte alpha)
    {
        if (!Veils.TryGetValue(alpha, out var brush))
            Veils[alpha] = brush = new SolidColorBrush(WithAlpha(Brush("Foreground").Color, alpha));
        return brush;
    }

    /// <summary>Turns a color written for the dark design into the matching theme brush.</summary>
    public static IBrush Paint(string dark) => dark.ToUpperInvariant() switch
    {
        "#FFFFFF" => Brush("Foreground"),
        "#E4E4E4" => Brush("CardFg"),
        "#A0A0A0" => Brush("MutedFg"),
        "#070707" => Brush("PrimaryFg"),
        "#61C554" => Brush("Success"),
        "#EC6A5E" => Brush("Destructive"),
        var color when color.Length == 9 && color.EndsWith("FFFFFF") => Veil(Color.Parse(color).A),
        var color => new SolidColorBrush(Color.Parse(color)),
    };

    /// <summary>The color of an entry in the theme chosen in the settings.</summary>
    public static Color ColorOf(Entry entry)
    {
        var settings = AppSettings.Current;
        if (settings.Theme == "Custom" && settings.CustomColors.TryGetValue(entry.Key, out var own)
            && Color.TryParse(own, out var custom))
            return custom;
        var light = settings.Theme == "Light" || (settings.Theme == "System" && SystemIsLight());
        return Color.Parse(light ? entry.Light : entry.Dark);
    }

    public static void Apply()
    {
        if (Application.Current is not { } app) return;
        foreach (var entry in Entries) Brush(entry.Key).Color = ColorOf(entry);

        var background = Brush("Background").Color;
        var foreground = Brush("Foreground").Color;
        var light = (0.299 * background.R + 0.587 * background.G + 0.114 * background.B) > 128;

        foreach (var (alpha, veil) in Veils) veil.Color = WithAlpha(foreground, alpha);
        Brush("PrimaryHover").Color = Mix(Brush("Primary").Color, background, 0.12);
        Brush("DestructiveHover").Color = Mix(Brush("Destructive").Color, background, 0.12);
        Brush("Overlay").Color = light ? Color.Parse("#66000000") : WithAlpha(background, 0xB3);
        Brush("Knob").Color = light ? Colors.White : foreground;

        // Quiet fills, tinted from the theme's own colors.
        Brush("Fg5").Color = WithAlpha(foreground, 0x0D);
        Brush("Fg8").Color = WithAlpha(foreground, 0x14);
        Brush("Fg12").Color = WithAlpha(foreground, 0x1F);
        Brush("Primary8").Color = WithAlpha(Brush("Primary").Color, 0x14);
        Brush("Ring").Color = WithAlpha(Brush("Primary").Color, 0xB3);

        foreach (var (key, brush) in Brushes) app.Resources["Un." + key] = brush;

        // The parts that come from the Fluent theme.
        foreach (var state in new[] { "", "PointerOver", "Pressed" })
        {
            app.Resources["SliderTrackValueFill" + state] = Brush("Primary");
            app.Resources["SliderThumbBackground" + state] = Brush("Primary");
        }
        app.Resources["SliderTrackFill"] = Veil(0x26);
        app.Resources["SliderTrackFillPointerOver"] = Veil(0x33);
        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
    }

    private static bool SystemIsLight() =>
        Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Light;

    private static Color WithAlpha(Color c, byte alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * amount),
        (byte)(a.G + (b.G - a.G) * amount),
        (byte)(a.B + (b.B - a.B) * amount));
}

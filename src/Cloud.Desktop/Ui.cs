using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Cloud.Core.Devices;

namespace Cloud.Desktop;

/// <summary>Small builders for controls created in code.</summary>
internal static class Ui
{
    // Outline icons on a 24x24 grid, in the style of Lucide (ISC).
    public const string Search = "M19 11a8 8 0 1 1-16 0 8 8 0 0 1 16 0z M21 21l-4.3-4.3";
    public const string Plus = "M5 12h14 M12 5v14";
    public const string Help = "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0z M9.1 9a3 3 0 0 1 5.8 1c0 2-3 3-3 3 M12 17h.01";
    public const string More = "M5 12h.01 M12 12h.01 M19 12h.01";
    public const string Phone = "M7 2h10a2 2 0 0 1 2 2v16a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2z M12 18h.01";
    public const string Tablet = "M6 2h12a2 2 0 0 1 2 2v16a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2z M12 18h.01";
    public const string Monitor = "M4 3h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M8 21h8 M12 17v4";

    public const string Close = "M18 6L6 18 M6 6l12 12";
    public const string Check = "M20 6L9 17l-5-5";
    public const string Copy = "M10 8h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H10a2 2 0 0 1-2-2V10a2 2 0 0 1 2-2z M4 16a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2";
    public const string FolderOpen = "M3 6a2 2 0 0 1 2-2h4l2 3h8a2 2 0 0 1 2 2v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z";
    public const string Trash = "M3 6h18 M19 6l-1 14a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2L5 6 M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2 M10 11v6 M14 11v6";
    public const string Archive = "M3 3h18a1 1 0 0 1 1 1v3a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8 M10 12h4";
    public const string Restore = "M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5";
    public const string Info = "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0z M12 16v-4 M12 8h.01";
    public const string Keyboard = "M4 4h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M6 8h.01 M10 8h.01 M14 8h.01 M18 8h.01 M8 12h.01 M12 12h.01 M16 12h.01 M7 16h10";

    public static FontFamily Mono { get; } = new("Cascadia Mono, Consolas, Menlo, monospace");

    /// <summary>An icon and a label side by side, for the inside of a button.</summary>
    public static StackPanel IconText(string icon, string text, string iconColor = "#A0A0A0")
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        panel.Children.AddRange([Icon(icon, 14, iconColor), Text(text)]);
        return panel;
    }

    /// <summary>An icon on a small tinted square or circle.</summary>
    public static Border Tile(Control icon, double size, double radius) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new Avalonia.CornerRadius(radius),
        Background = Skin.Veil(0x14),
        Child = icon,
    };

    public static Control Icon(string data, double size = 14, string color = "#FFFFFF")
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Stroke = Skin.Paint(color),
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
        });
        return new Viewbox { Width = size, Height = size, Child = canvas };
    }

    public static string KindIcon(DeviceKind kind) => kind switch
    {
        DeviceKind.Phone => Phone,
        DeviceKind.Tablet => Tablet,
        _ => Monitor,
    };

    public static TextBlock Text(string text, bool muted = false, double size = 12)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis };
        if (muted) block.Classes.Add("muted");
        return block;
    }

    public static TextBlock Title(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.Classes.Add("title");
        return block;
    }

    public static TextBlock Paragraph(string text)
    {
        var block = Text(text, muted: true);
        block.TextWrapping = TextWrapping.Wrap;                 
        return block;
    }

    public static Button Button(string text, Action click, string style = "")
    {
        var button = new Button { Content = text };
        if (style.Length > 0) button.Classes.Add(style);
        button.Click += (_, _) => click();
        return button;
    }

    public static StackPanel Actions(params Control[] buttons)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Avalonia.Thickness(0, 6, 0, 0),
        };
        panel.Children.AddRange(buttons);
        return panel;
    }

    /// <summary>The table layout shared by the header and every row.</summary>
    public static Grid Columns(params Control[] cells)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("32,*,80,110,150,100,32") };
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            grid.Children.Add(cells[i]);
        }
        return grid;
    }
}

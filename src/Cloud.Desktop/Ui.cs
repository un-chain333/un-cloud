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

    public static Control Icon(string data, double size = 14, string color = "#FFFFFF")
    {
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Stroke = Brush.Parse(color),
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

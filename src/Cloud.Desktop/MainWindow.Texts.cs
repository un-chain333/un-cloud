using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Cloud.Desktop;

/// <summary>The Texts tab in the header, its rail button and short toast messages.</summary>
public partial class MainWindow
{
    private const string TextsGlyph = "M4 5h16 M4 10h16 M4 15h10 M4 20h7";

    private TextsView? _texts;
    private Button? _textsRail;
    private Border? _textsUnderline;

    private void InitTexts()
    {
        var underline = new Border
        {
            Height = 2,
            CornerRadius = new CornerRadius(1),
            Background = Skin.Brush("Foreground"),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
            Margin = new Thickness(4, 0, 4, 7),
            IsVisible = false,
        };
        var tab = new Grid { Background = Brushes.Transparent, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand), Margin = new Thickness(6, 0, 0, 0) };
        tab.Children.Add(new TextBlock { Text = "Texts", FontSize = 12, FontWeight = FontWeight.Medium, Margin = new Thickness(4, 0) });
        tab.Children.Add(underline);
        tab.Classes.Add("pressable");
        tab.PointerPressed += (_, e) => { e.Handled = true; ShowTexts(); };
        ((StackPanel)FilesTab.Parent!).Children.Add(tab);
        _textsUnderline = underline;

        _textsRail = new Button { Content = Ui.Icon(TextsGlyph), Width = 28, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
        _textsRail.Classes.Add("ghost");
        _textsRail.Click += (_, _) => ShowTexts();
        ToolTip.SetTip(_textsRail, "Texts");
        // Right under Devices, before the file sections.
        Rail.Children.Insert(Rail.Children.IndexOf(DevicesRail.Parent as Control) + 1, Marked(_textsRail));
    }

    private void ShowTexts()
    {
        if (_texts is null) return;
        HideSettings();
        Highlight(files: false, null);
        SetMark(DevicesRail, false);
        DevicesRail.Background = Brushes.Transparent;
        SetMark(_textsRail!, true);
        _textsRail!.Background = Skin.Veil(0x14);

        DevicesPage.IsVisible = FilesPage.IsVisible = false;
        DevicesUnderline.IsVisible = FilesUnderline.IsVisible = false;
        NewButton.IsVisible = false;
        _textsUnderline!.IsVisible = true;
        Search.PlaceholderText = "Search texts...";
        Search.Text = "";

        _texts.Refresh();
        Grid.SetColumn(_texts, 1);
        ((Grid)DevicesPage.Parent!).Children.Add(_texts);
        Motion.Enter(_texts);
    }

    private void HideTexts()
    {
        if (_texts is null || !((Grid)DevicesPage.Parent!).Children.Remove(_texts)) return;
        _textsUnderline!.IsVisible = false;
        SetMark(_textsRail!, false);
        _textsRail!.Background = Brushes.Transparent;
    }

    /// <summary>A short message in the corner.</summary>
    internal async void Toast(string message)
    {
        var card = new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(10),
            Classes = { "card" },
            BorderThickness = new Thickness(1),
            Child = Ui.Text(message),
        };
        _toasts.Children.Add(card);
        Motion.Enter(card, "translateX(40px)");
        await Task.Delay(2500);
        card.Opacity = 0;
        await Task.Delay(200);
        _toasts.Children.Remove(card);
    }
}

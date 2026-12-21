using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Cloud.Desktop;

/// <summary>Own window buttons, the selection mark in the rail and the settings page.</summary>
public partial class MainWindow
{
    private const string Gear = "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-2.9 1.2v.2a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-2.9-1.2l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0-1.2-2.9H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.2-2.9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 2.9-1.2V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 2.9 1.2l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0 1.2 2.9h.2a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z";

    private readonly Dictionary<Control, Border> _marks = [];
    private Button? _settingsButton;
    private SettingsView? _settingsView;

    private void InitChrome()
    {
        InitWindowButtons();
        InitRail();
        InitTexts();
    }

    private void InitWindowButtons()
    {
        var header = (Grid)Header.Child!;
        header.Margin = new Thickness(12, 0, 0, 0);
        header.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
        Button Caption(string icon, Action click)
        {
            var button = new Button { Content = Ui.Icon(icon, 12, "#A0A0A0") };
            button.Classes.Add("caption");
            button.Click += (_, _) => click();
            panel.Children.Add(button);
            return button;
        }

        Caption("M4 12h16", () => WindowState = WindowState.Minimized);
        var maximize = Caption("M4 4h16v16H4z", ToggleMaximize);
        Caption("M5 5l14 14 M19 5L5 19", Close).Classes.Add("close");
        Grid.SetColumn(panel, 4);
        header.Children.Add(panel);

        PropertyChanged += (_, e) =>
        {
            // A maximized window reaches past the screen edges; this pulls the content back in.
            if (e.Property == OffScreenMarginProperty) ((Grid)Content!).Margin = OffScreenMargin;
            if (e.Property == WindowStateProperty)
                maximize.Content = Ui.Icon(WindowState == WindowState.Maximized
                    ? "M4 8h12v12H4z M8 8V4h12v12h-4"
                    : "M4 4h16v16H4z", 12, "#A0A0A0");
        };
    }

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void InitRail()
    {
        foreach (var item in new Control[] { DevicesRail }.Concat(_sections.Select(s => (Control)s.Button)).ToList())
        {
            var index = Rail.Children.IndexOf(item);
            Rail.Children.RemoveAt(index);
            Rail.Children.Insert(index, Marked(item));
        }

        _settingsButton = new Button { Content = Ui.Icon(Gear), Width = 28, HorizontalAlignment = HorizontalAlignment.Center };
        _settingsButton.Classes.Add("ghost");
        _settingsButton.Click += (_, _) => ShowSettingsPage();
        ToolTip.SetTip(_settingsButton, "Settings");

        // Settings stays at the bottom of the rail, the rest scrolls above it.
        var scroll = (ScrollViewer)Rail.Parent!;
        var border = (Border)scroll.Parent!;
        border.Child = null;
        var dock = new DockPanel();
        var bottom = Marked(_settingsButton);
        bottom.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(bottom);
        dock.Children.Add(scroll);
        border.Child = dock;

        Highlight(files: false, null);
    }

    private Control Marked(Control item)
    {
        var mark = new Border
        {
            Width = 2,
            Height = 18,
            CornerRadius = new CornerRadius(0, 2, 2, 0),
            Background = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
        };
        var grid = new Grid();
        grid.Children.Add(item);
        grid.Children.Add(mark);
        _marks[item] = mark;
        return grid;
    }

    private void SetMark(Control item, bool on)
    {
        if (!_marks.TryGetValue(item, out var mark)) return;
        if (on && !mark.IsVisible) Motion.Enter(mark, "scaleY(0.2)");
        mark.IsVisible = on;
    }

    private void ShowSettingsPage()
    {
        HideSettings();
        Highlight(files: false, null);
        SetMark(DevicesRail, false);
        DevicesRail.Background = Brushes.Transparent;
        SetMark(_settingsButton!, true);
        _settingsButton!.Background = Brush.Parse("#14FFFFFF");

        DevicesPage.IsVisible = FilesPage.IsVisible = false;
        DevicesUnderline.IsVisible = FilesUnderline.IsVisible = false;
        Search.IsVisible = NewButton.IsVisible = false;
        // The search box held the flexible space's neighbour; keep Help on the right.
        _settingsView = new SettingsView(this, _sounds, _files, _server?.Files);
        Grid.SetColumn(_settingsView, 1);
        ((Grid)DevicesPage.Parent!).Children.Add(_settingsView);
        Motion.Enter(_settingsView);
    }

    private void HideSettings()
    {
        HideTexts();
        if (_settingsView is null) return;
        ((Grid)DevicesPage.Parent!).Children.Remove(_settingsView);
        _settingsView = null;
        Search.IsVisible = true;
        SetMark(_settingsButton!, false);
        _settingsButton!.Background = Brushes.Transparent;
    }
}

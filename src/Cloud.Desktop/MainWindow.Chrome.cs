using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Cloud.Core.Files;

namespace Cloud.Desktop;

/// <summary>Own window buttons, the selection mark in the rail and the settings page.</summary>
public partial class MainWindow
{
    private const string Gear = "M12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-2.9 1.2v.2a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-2.9-1.2l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0-1.2-2.9H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.2-2.9l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 2.9-1.2V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 2.9 1.2l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0 1.2 2.9h.2a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z";

    private readonly Dictionary<Control, Border> _marks = [];
    private Button? _settingsButton;
    /// <summary>The settings, trash or archive page, when one is open.</summary>
    private Control? _extraPage;
    private Button? _moreButton;
    private readonly StackPanel _pageTitle = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 8,
        VerticalAlignment = VerticalAlignment.Center,
        IsVisible = false,
    };

    private void InitChrome()
    {
        InitWindowButtons();
        InitLogo();
        InitRail();
        InitTexts();
        ((Grid)Header.Child!).Children.Add(_pageTitle);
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

    /// <summary>The cloud at the top of the rail leads back to the start page.</summary>
    private void InitLogo()
    {
        var logo = (Control)Rail.Children[0];
        Rail.Children.RemoveAt(0);
        var button = new Border
        {
            Child = logo,
            Width = 28,
            Height = 28,
            Background = Brushes.Transparent,
            HorizontalAlignment = HorizontalAlignment.Center,
            Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
        };
        button.Classes.Add("pressable");
        button.PointerPressed += (_, _) => ShowPage(files: false);
        ToolTip.SetTip(button, "Home");
        Rail.Children.Insert(0, button);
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

        // Beside the button, growing upwards; every item says what it is for.
        var menu = new MenuFlyout { Placement = PlacementMode.RightEdgeAlignedBottom, HorizontalOffset = 8 };
        void Item(string icon, string text, string hint, Action click)
        {
            var title = Ui.Text(text);
            title.FontWeight = FontWeight.Medium;
            var header = new StackPanel { Width = 180 };
            header.Children.AddRange([title, Ui.Text(hint, muted: true, size: 11)]);
            var item = new MenuItem { Header = header, Icon = Ui.Icon(icon, 12, "#A0A0A0") };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        Item(Ui.Keyboard, "Keyboard shortcuts", "Keys that work here", ShowShortcuts);
        Item(Ui.Trash, "Trash", "Restore deleted files", () => ShowShelf(Shelf.Trash));
        Item(Ui.Archive, "Archive", "Files you put away", () => ShowShelf(Shelf.Archive));
        Item(Ui.Info, "About", "Version and updates", ShowAbout);
        _moreButton = new Button { Content = Ui.Icon(Ui.More, color: "#A0A0A0"), Width = 28, HorizontalAlignment = HorizontalAlignment.Center, Flyout = menu };
        _moreButton.Classes.Add("ghost");
        ToolTip.SetTip(_moreButton, "Trash, archive, about");

        // Settings stays at the bottom of the rail, the rest scrolls above it.
        var scroll = (ScrollViewer)Rail.Parent!;
        var border = (Border)scroll.Parent!;
        border.Child = null;
        var dock = new DockPanel();
        var bottom = Marked(_settingsButton);
        bottom.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(bottom, Dock.Bottom);
        dock.Children.Add(bottom);
        DockPanel.SetDock(_moreButton, Dock.Bottom);
        _moreButton.Margin = new Thickness(0, 4);
        dock.Children.Add(_moreButton);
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
            Background = Skin.Brush("Foreground"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
        };
        var grid = new Grid();
        grid.Children.Add(item);
        grid.Children.Add(mark);
        _marks[item] = mark;
        TintIcon(item, false);
        return grid;
    }

    /// <summary>The open section is white, the others a little gray, like in the reference app.</summary>
    private static void TintIcon(Control item, bool on)
    {
        var content = item switch { Button button => button.Content as Control, Border border => border.Child, _ => null };
        if (content is Viewbox { Child: Canvas canvas } && canvas.Children.FirstOrDefault() is Avalonia.Controls.Shapes.Path path)
            path.Stroke = Skin.Brush(on ? "Foreground" : "MutedFg");
    }

    private void SetMark(Control item, bool on)
    {
        if (!_marks.TryGetValue(item, out var mark)) return;
        TintIcon(item, on);
        if (on && !mark.IsVisible) Motion.Enter(mark, "scaleY(0.2)");
        mark.IsVisible = on;
    }

    private void ShowSettingsPage()
    {
        ShowExtraPage(Gear, "Settings", new SettingsView(_sounds, _files, _server?.Files));
        SetMark(_settingsButton!, true);
        _settingsButton!.Background = Skin.Veil(0x14);
    }

    private void ShowShelf(Shelf shelf)
    {
        if (_server is null) return;
        var icon = shelf == Shelf.Trash ? Ui.Trash : Ui.Archive;
        ShowExtraPage(icon, shelf.ToString(), new ShelfView(this, _server.Files, shelf, () => Search.Text ?? ""));
        // The pages of the "…" menu are searched with the header's box.
        Search.Text = "";
        Search.PlaceholderText = shelf == Shelf.Trash ? "Search trash..." : "Search archive...";
        Search.IsVisible = true;
        _moreButton!.Background = Skin.Veil(0x14);
    }

    /// <summary>A page without tabs: the header shows its icon and name instead.</summary>
    private void ShowExtraPage(string icon, string title, Control page)
    {
        HideSettings();
        Highlight(files: false, null);
        SetMark(DevicesRail, false);
        DevicesRail.Background = Brushes.Transparent;

        DevicesPage.IsVisible = FilesPage.IsVisible = false;
        DevicesUnderline.IsVisible = FilesUnderline.IsVisible = false;
        Search.IsVisible = NewButton.IsVisible = false;
        ((Control)FilesTab.Parent!).IsVisible = false;
        _pageTitle.Children.Clear();
        var name = Ui.Text(title);
        name.FontWeight = FontWeight.SemiBold;
        _pageTitle.Margin = new Thickness(4, 0, 0, 0);
        _pageTitle.Children.AddRange([Ui.Tile(Ui.Icon(icon, 12, "#A0A0A0"), 20, 6), name]);
        _pageTitle.IsVisible = true;

        _extraPage = page;
        Grid.SetColumn(page, 1);
        ((Grid)DevicesPage.Parent!).Children.Add(page);
        Motion.Enter(page);
    }

    private void HideSettings()
    {
        HideTexts();
        if (_extraPage is null) return;
        ((Grid)DevicesPage.Parent!).Children.Remove(_extraPage);
        _extraPage = null;
        _pageTitle.IsVisible = false;
        ((Control)FilesTab.Parent!).IsVisible = true;
        Search.IsVisible = true;
        SetMark(_settingsButton!, false);
        _settingsButton!.Background = Brushes.Transparent;
        _moreButton!.Background = Brushes.Transparent;
    }
}

// Layout after Donut Browser (components/trash-page.tsx), (C) 2025 zhom, AGPL-3.0.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Cloud.Core.Files;
using Cloud.Core.Sounds;

namespace Cloud.Desktop;

/// <summary>The Trash and Archive pages: kind tabs and a table with actions on hover.</summary>
internal sealed class ShelfView : DockPanel
{
    private const string Columns = "32,*,80,150,90,72";

    private readonly MainWindow _window;
    private readonly FileStorage _files;
    private readonly Shelf _shelf;
    private readonly Func<string> _query;
    private readonly StackPanel _tabs = new() { Orientation = Orientation.Horizontal, Spacing = 12 };
    private readonly Button? _empty;
    private readonly Border _head;
    private readonly ContentControl _content = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch,
    };
    /// <summary>null shows everything, true only folders, false only files.</summary>
    private bool? _folders;

    public ShelfView(MainWindow window, FileStorage files, Shelf shelf, Func<string> query)
    {
        _window = window;
        _files = files;
        _shelf = shelf;
        _query = query;
        Margin = new Thickness(8, 8, 8, 0);

        var toolbar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = 32, Margin = new Thickness(4, 0, 0, 4) };
        toolbar.Children.Add(_tabs);
        if (shelf == Shelf.Trash)
        {
            _empty = new Button { Content = Ui.IconText(Ui.Trash, "Empty trash") };
            _empty.Classes.Add("soft");
            _empty.Click += (_, _) => ConfirmEmpty();
            Grid.SetColumn(_empty, 1);
            toolbar.Children.Add(_empty);
        }
        SetDock(toolbar, Dock.Top);
        Children.Add(toolbar);

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(4, 0) };
        var titles = new[] { "", "Name", "Kind", shelf == Shelf.Trash ? "Deleted" : "Archived", "Size" };
        for (var i = 1; i < titles.Length; i++)
        {
            var title = Ui.Text(titles[i], muted: true);
            Grid.SetColumn(title, i);
            head.Children.Add(title);
        }
        _head = new Border { Height = 32, CornerRadius = new CornerRadius(10), Background = Skin.Brush("Muted"), Child = head };
        SetDock(_head, Dock.Top);
        Children.Add(_head);
        Children.Add(_content);

        // Subscribed only while on screen, so closed pages are not kept alive.
        AttachedToVisualTree += (_, _) => { _files.Changed += OnChanged; Refresh(); };
        DetachedFromVisualTree += (_, _) => _files.Changed -= OnChanged;
    }

    private void OnChanged() => Dispatcher.UIThread.Post(Refresh);

    public void Refresh() => Try(() =>
    {
        var all = _files.Shelved(_shelf);
        var folders = all.Count(i => i.IsFolder);
        // A kind whose last entry left falls back to everything.
        if (_folders is { } kind && all.All(i => i.IsFolder != kind)) _folders = null;

        _tabs.Children.Clear();
        Tab("All", all.Count, null);
        if (all.Count - folders > 0) Tab("Files", all.Count - folders, false);
        if (folders > 0) Tab("Folders", folders, true);
        if (_empty is not null) _empty.IsVisible = all.Count > 0;

        var query = _query().Trim();
        var shown = all.Where(i => (_folders is null || i.IsFolder == _folders)
            && i.OriginalPath.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        _head.IsVisible = shown.Count > 0;
        if (shown.Count == 0)
        {
            _content.Content = all.Count == 0 ? Empty() : Ui.Text("No results", muted: true);
            if (_content.Content is TextBlock none)
            {
                none.HorizontalAlignment = HorizontalAlignment.Center;
                none.VerticalAlignment = VerticalAlignment.Center;
            }
            return;
        }
        var rows = new StackPanel();
        foreach (var item in shown) rows.Children.Add(Row(item));
        _content.Content = new ScrollViewer { Content = rows };
    });

    private void Tab(string name, int count, bool? folders)
    {
        var on = _folders == folders;
        var label = Ui.Text(name);
        label.FontWeight = on ? FontWeight.Medium : FontWeight.Normal;
        label.Foreground = Skin.Brush(on ? "Foreground" : "MutedFg");
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(2, 0) };
        line.Children.AddRange([label, Ui.Text(count.ToString(), muted: true, size: 11)]);
        var tab = new Grid { Background = Brushes.Transparent, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
        tab.Children.Add(line);
        tab.Children.Add(new Border
        {
            Height = 2,
            CornerRadius = new CornerRadius(1),
            Background = Skin.Brush("Foreground"),
            VerticalAlignment = VerticalAlignment.Bottom,
            IsVisible = on,
        });
        tab.Classes.Add("pressable");
        tab.PointerPressed += (_, _) => { _folders = folders; Refresh(); };
        _tabs.Children.Add(tab);
    }

    private Control Empty()
    {
        var trash = _shelf == Shelf.Trash;
        var tile = Ui.Tile(Ui.Icon(trash ? Ui.Trash : Ui.Archive, 20, "#A0A0A0"), 48, 24);
        tile.HorizontalAlignment = HorizontalAlignment.Center;
        var title = Ui.Text(trash ? "The trash is empty" : "The archive is empty", size: 14);
        title.FontWeight = FontWeight.Medium;
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var description = Ui.Paragraph(trash
            ? "Deleted files and folders stay here until you remove them for good."
            : "Archived files are out of the way and hidden from phones. Restore one to use it again.");
        description.TextAlignment = TextAlignment.Center;
        description.MaxWidth = 320;
        var panel = new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.AddRange([tile, title, description]);
        return panel;
    }

    private Control Row(ShelvedItem item)
    {
        var icon = Ui.Icon(FileKinds.For(new StorageEntry(item.OriginalPath, item.Name, item.IsFolder, item.Size, item.When)).Icon, color: "#A0A0A0");
        var name = Ui.Text(item.Name, size: 13);
        name.FontWeight = FontWeight.Medium;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(name);
        var slash = item.OriginalPath.LastIndexOfAny(['/', '\\']);
        if (slash > 0) text.Children.Add(Ui.Text(item.OriginalPath[..slash], muted: true, size: 11));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(Action(Ui.Restore, "Restore", "#A0A0A0", () => Try(() =>
        {
            _files.Restore(_shelf, item.Id);
            _window.Cue(UiSound.Restore);
        })));
        if (_shelf == Shelf.Trash)
            actions.Children.Add(Action(Ui.Trash, "Delete forever", "#EC6A5E", () => ConfirmPurge(item)));

        var line = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(4) };
        var cells = new Control[]
        {
            icon,
            text,
            Ui.Text(item.IsFolder ? "Folder" : "File", muted: true),
            Ui.Text(item.When.LocalDateTime.ToString("g"), muted: true),
            Ui.Text(Size(item.Size), muted: true),
            actions,
        };
        for (var i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            line.Children.Add(cells[i]);
        }
        var row = new Border { Child = line };
        row.Classes.Add("row");
        return row;
    }

    private static Button Action(string icon, string label, string color, Action click)
    {
        var button = new Button { Content = Ui.Icon(icon, color: color), Width = 28 };
        button.Classes.Add("quiet");
        button.Classes.Add("reveal");
        button.Padding = new Thickness(0);
        button.Click += (_, _) => click();
        ToolTip.SetTip(button, label);
        return button;
    }

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB",
    };

    private void ConfirmPurge(ShelvedItem item) => _window.ShowDialog(
        Ui.Title($"Delete {item.Name} forever?"),
        Ui.Paragraph("This cannot be undone."),
        Ui.Actions(
            Ui.Button("Cancel", _window.CloseDialog, "soft"),
            Ui.Button("Delete", () =>
            {
                _window.Cue(UiSound.Trash);
                _window.CloseDialog();
                Try(() => _files.Purge(_shelf, item.Id));
            }, "destructive")));

    private void ConfirmEmpty() => _window.ShowDialog(
        Ui.Title("Empty the trash?"),
        Ui.Paragraph("Everything in it is deleted for good."),
        Ui.Actions(
            Ui.Button("Cancel", _window.CloseDialog, "soft"),
            Ui.Button("Empty", () =>
            {
                _window.Cue(UiSound.Trash);
                _window.CloseDialog();
                Try(() =>
                {
                    foreach (var item in _files.Shelved(_shelf)) _files.Purge(_shelf, item.Id);
                });
            }, "destructive")));

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _window.Toast(error.Message);
            _window.Cue(UiSound.Error);
        }
    }
}

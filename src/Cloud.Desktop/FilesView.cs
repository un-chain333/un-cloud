using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Cloud.Core.Files;

namespace Cloud.Desktop;

/// <summary>The Files page: breadcrumbs, table or grid, selection and file actions.</summary>
internal sealed class FilesView : DockPanel
{
    private readonly MainWindow _window;
    private readonly FileStorage _files;
    private readonly Func<string> _query;
    private readonly Action<string> _rememberRoot;
    private readonly StackPanel _crumbs = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly StackPanel _toolbar = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly ContentControl _content = new();
    private readonly HashSet<string> _selected = [];
    private string _folder = "";
    private bool _grid;
    private string _sort = "Name";
    private bool _descending;
    private readonly HashSet<string> _seen = [];
    private bool _shownOnce;
    /// <summary>The rail section being shown; null means browsing folders.</summary>
    private FileCategory? _category;

    public event Action? CategoryLeft;

    public void ShowCategory(FileCategory? category)
    {
        _category = category;
        _folder = "";
        _selected.Clear();
        Refresh();
    }

    private void LeaveCategory()
    {
        if (_category is null) return;
        _category = null;
        CategoryLeft?.Invoke();
    }

    public FilesView(MainWindow window, FileStorage files, Func<string> query, Action<string> rememberRoot)
    {
        _window = window;
        _files = files;
        _query = query;
        _rememberRoot = rememberRoot;

        var top = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 6) };
        top.Children.Add(_toolbar);
        top.Children.Add(_crumbs);
        SetDock(top, Dock.Top);
        Children.Add(top);
        Children.Add(new ScrollViewer { Content = _content });

        Background = Brushes.Transparent; // so that drops land on empty space too
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (e.DataTransfer.TryGetFiles() is not null) _window.ShowDropHint();
        });
        _files.Changed += () => Dispatcher.UIThread.Post(Refresh);
        Refresh();
    }

    public void Refresh()
    {
        Try(() =>
        {
            if (_folder.Length > 0 && !_files.Folders().Contains(_folder)) _folder = "";
            var query = _query().Trim();
            // A section gathers its kind from every folder.
            IEnumerable<StorageEntry> entries = _category is { } category
                ? _files.Search(query).Where(e => FileKinds.For(e).Category == category)
                : query.Length > 0 ? _files.Search(query) : _files.List(_folder);
            Func<StorageEntry, IComparable> key = _sort switch
            {
                "Type" => e => FileKinds.For(e).Name,
                "Size" => e => e.Size,
                "Added" => e => e.Added,
                _ => e => e.Name.ToLowerInvariant(),
            };
            var folders = entries.OrderByDescending(e => e.IsFolder);
            var sorted = (_descending ? folders.ThenByDescending(key) : folders.ThenBy(key)).ToList();
            _selected.IntersectWith(sorted.Select(e => e.Path));

            BuildToolbar();
            BuildCrumbs();
            _content.Content = sorted.Count == 0 ? Empty(query.Length > 0 ? "Nothing matches"
                    : _category is null ? "Drop files here or press Upload" : "No files of this type yet")
                : _grid ? GridView(sorted)
                : TableView(sorted);
            _shownOnce = true;
        });
    }

    private void BuildToolbar()
    {
        _toolbar.Children.Clear();
        _toolbar.Children.Add(Ui.Button("Upload", () => _ = Upload(), "primary"));
        _toolbar.Children.Add(Ui.Button("New Folder", NewFolder));
        _toolbar.Children.Add(Ui.Button(_grid ? "Table View" : "Grid View", () => { _grid = !_grid; Refresh(); }));
        _toolbar.Children.Add(Ui.Button("Storage folder", () => _ = ChooseRoot()));
        if (_selected.Count == 0) return;
        var chosen = _selected.ToList();
        _toolbar.Children.Add(Ui.Button($"Move ({chosen.Count})", () => PickFolder(chosen, copy: false)));
        _toolbar.Children.Add(Ui.Button("Copy", () => PickFolder(chosen, copy: true)));
        _toolbar.Children.Add(Ui.Button("Archive", () => ArchiveItems(chosen)));
        _toolbar.Children.Add(Ui.Button("Delete", () => ConfirmDelete(chosen), "danger"));
    }

    private void ArchiveItems(List<string> paths) => Try(() =>
    {
        paths.ForEach(_files.Archive);
        _window.Toast(paths.Count == 1 ? "Moved to the archive" : $"{paths.Count} items moved to the archive");
    });

    private static Grid Cells(params Control[] content)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("32,36,*,140,90,130") };
        for (var i = 0; i < content.Length; i++)
        {
            Grid.SetColumn(content[i], i);
            grid.Children.Add(content[i]);
        }
        return grid;
    }

    /// <summary>A column title; pressing it sorts, pressing again reverses.</summary>
    private Button Heading(string name)
    {
        var label = _sort != name ? name : name + (_descending ? "  ↓" : "  ↑");
        var button = Ui.Button(label, () =>
        {
            _descending = _sort == name && !_descending;
            _sort = name;
            Refresh();
        }, "ghost");
        button.HorizontalAlignment = HorizontalAlignment.Left;
        return button;
    }

    private void BuildCrumbs()
    {
        _crumbs.Children.Clear();
        if (_category is null && _folder.Length == 0)
        {
            _crumbs.Children.Add(Tab("All", _files.Search("").Count(e => !e.IsFolder)));
            return;
        }
        if (_category is { } shown)
        {
            var count = _files.Search("").Count(e => !e.IsFolder && FileKinds.For(e).Category == shown);
            if (shown == FileCategory.Folders) count = _files.Folders().Count - 1;
            _crumbs.Children.Add(Tab(FileKinds.Section(shown).Title, count));
            return;
        }
        _crumbs.Children.Add(Crumb("All", ""));
        var path = "";
        foreach (var part in _folder.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            path = path.Length == 0 ? part : path + "/" + part;
            _crumbs.Children.Add(Ui.Text("/", muted: true));
            _crumbs.Children.Add(Crumb(part, path));
        }
    }

    /// <summary>The name of the open section with the number of items, underlined like a tab.</summary>
    private static Control Tab(string name, int count)
    {
        var title = Ui.Text(name);
        title.FontWeight = FontWeight.Medium;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        line.Children.AddRange([title, Ui.Text(count.ToString(), muted: true, size: 11)]);
        var tab = new StackPanel { Spacing = 5, Margin = new Thickness(6, 4, 0, 0) };
        tab.Children.AddRange([line, new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = Skin.Brush("Foreground") }]);
        return tab;
    }

    private Button Crumb(string name, string path) =>
        Ui.Button(name, () => { LeaveCategory(); _folder = path; Refresh(); }, "ghost");

    private Control Empty(string message)
    {
        var text = Ui.Text(message, muted: true);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.Margin = new Thickness(0, 80, 0, 0);
        return text;
    }

    private Control TableView(List<StorageEntry> entries)
    {
        var rows = new StackPanel();
        var all = new CheckBox { IsChecked = entries.All(e => _selected.Contains(e.Path)) };
        ToolTip.SetTip(all, "Select all");
        all.Click += (_, _) =>
        {
            if (all.IsChecked == true) _selected.UnionWith(entries.Select(e => e.Path));
            else _selected.Clear();
            Refresh();
        };
        rows.Children.Add(new Border
        {
            Height = 32,
            CornerRadius = new CornerRadius(10),
            Background = Skin.Brush("Muted"),
            Margin = new Thickness(0, 0, 0, 4),
            Child = Cells(all, new Panel(), Heading("Name"), Heading("Type"), Heading("Size"), Heading("Added")),
        });
        foreach (var entry in entries)
        {
            var box = new CheckBox { IsChecked = _selected.Contains(entry.Path) };
            box.IsCheckedChanged += (_, _) =>
            {
                if (box.IsChecked == true) _selected.Add(entry.Path);
                else _selected.Remove(entry.Path);
                BuildToolbar();
            };
            var kind = FileKinds.For(entry);
            var icon = new Button { Content = Ui.Icon(kind.Icon), Width = 28, Padding = new Thickness(0) };
            icon.Click += (_, _) => Open(entry);
            icon.DoubleTapped += (_, e) => e.Handled = true; // the two clicks have already opened it
            if (IsImage(entry)) Thumbnail(entry, 26, 26, 5, picture => icon.Content = picture);
            ToolTip.SetTip(icon, "Open");
            var name = Ui.Text(entry.Name, size: 13);
            name.FontWeight = FontWeight.Medium;

            var row = new Border
            {
                Child = Cells(
                    box, icon, name,
                    Ui.Text(kind.Name, muted: true),
                    Ui.Text(entry.IsFolder ? "—" : Size(entry.Size), muted: true),
                    Ui.Text(entry.Added.LocalDateTime.ToString("g"), muted: true)),
            };
            row.Classes.Add("row");
            Attach(row, entry);
            rows.Children.Add(row);
            if (_seen.Add(entry.Path) && _shownOnce) Motion.Enter(row);
        }
        return rows;
    }

    private Control GridView(List<StorageEntry> entries)
    {
        var panel = new WrapPanel();
        foreach (var entry in entries)
        {
            var stack = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(Ui.Icon(FileKinds.For(entry).Icon, 32, "#A0A0A0"));
            if (IsImage(entry)) Thumbnail(entry, 84, 52, 6, picture => stack.Children[0] = picture);
            var name = Ui.Text(entry.Name);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(name);
            var tile = new Border { Width = 116, Height = 96, Padding = new Thickness(8), Child = stack };
            tile.Classes.Add("row");
            ToolTip.SetTip(tile, entry.Name);
            Attach(tile, entry);
            panel.Children.Add(tile);
        }
        return panel;
    }

    private static readonly HashSet<string> ImageExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp" };
    private static readonly Dictionary<string, Bitmap> Thumbnails = [];
    private static readonly SemaphoreSlim ThumbnailGate = new(3);

    private static bool IsImage(StorageEntry entry) =>
        !entry.IsFolder && entry.Size is > 0 and < 60_000_000 && ImageExtensions.Contains(Path.GetExtension(entry.Name));

    /// <summary>
    /// Shows a small preview of the picture instead of the file-type icon. It is decoded small, off the UI thread,
    /// a few at a time, and remembered; if the file cannot be read the icon simply stays.
    /// </summary>
    private async void Thumbnail(StorageEntry entry, double width, double height, double radius, Action<Control> show)
    {
        try
        {
            var full = _files.FullPath(entry.Path);
            var key = full + "|" + entry.Size;
            if (!Thumbnails.TryGetValue(key, out var bitmap))
            {
                await ThumbnailGate.WaitAsync();
                try
                {
                    bitmap = await Task.Run(() =>
                    {
                        using var stream = File.OpenRead(full);
                        return Bitmap.DecodeToWidth(stream, 192);
                    });
                }
                finally { ThumbnailGate.Release(); }
                if (Thumbnails.Count > 300) Thumbnails.Clear();
                Thumbnails[key] = bitmap;
            }
            show(new Border
            {
                Width = width,
                Height = height,
                CornerRadius = new CornerRadius(radius),
                ClipToBounds = true,
                Child = new Image { Source = bitmap, Stretch = Stretch.UniformToFill },
            });
        }
        catch
        {
            // Not a readable picture: keep the icon.
        }
    }

    /// <summary>Double click and the context menu, the same in both views.</summary>
    private void Attach(Border element, StorageEntry entry)
    {
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open", () => Open(entry)));
        if (!entry.IsFolder) menu.Items.Add(Item("Save As...", () => _ = SaveAs(entry)));
        menu.Items.Add(Item("New Folder", NewFolder));
        menu.Items.Add(Item("Rename", () => Rename(entry)));
        menu.Items.Add(Item("Move To...", () => PickFolder([entry.Path], copy: false)));
        menu.Items.Add(Item("Copy...", () => PickFolder([entry.Path], copy: true)));
        menu.Items.Add(Item("Archive", () => ArchiveItems([entry.Path])));
        menu.Items.Add(Item("Delete", () => ConfirmDelete([entry.Path])));
        menu.Items.Add(Item("Properties", () => Properties(entry)));
        element.ContextMenu = menu;
        element.DoubleTapped += (_, _) => Open(entry);
    }

    private static MenuItem Item(string text, Action click)
    {
        var item = new MenuItem { Header = text };
        item.Click += (_, _) => click();
        return item;
    }

    private void Open(StorageEntry entry)
    {
        if (entry.IsFolder)
        {
            LeaveCategory();
            _folder = entry.Path;
            Refresh();
            return;
        }
        // A file received from a phone must not run on a double click.
        string[] risky = [".exe", ".bat", ".cmd", ".com", ".msi", ".ps1", ".vbs", ".js", ".scr", ".lnk", ".reg", ".jar", ".hta"];
        void Start() => Try(() => Process.Start(new ProcessStartInfo(_files.FullPath(entry.Path)) { UseShellExecute = true }));
        if (!risky.Contains(Path.GetExtension(entry.Name).ToLowerInvariant())) Start();
        else _window.ShowDialog(
            Ui.Title("Run " + entry.Name + "?"),
            Ui.Paragraph("This file can run code on your computer. Open it only if you know where it came from."),
            Ui.Actions(
                Ui.Button("Cancel", _window.CloseDialog, "primary"),
                Ui.Button("Run", () => { _window.CloseDialog(); Start(); }, "danger")));
    }

    private void NewFolder() => AskName("New Folder", "", name => _files.CreateFolder(_folder, name));

    private void Rename(StorageEntry entry) => AskName("Rename", entry.Name, name => _files.Rename(entry.Path, name));

    private void AskName(string title, string current, Action<string> apply)
    {
        var input = new TextBox { Text = current };
        void Save()
        {
            _window.CloseDialog();
            Try(() => apply(input.Text?.Trim() ?? ""));
        }
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        _window.ShowDialog(Ui.Title(title), input,
            Ui.Actions(Ui.Button("Cancel", _window.CloseDialog), Ui.Button("Save", Save, "primary")));
        Dispatcher.UIThread.Post(() => { input.Focus(); input.SelectAll(); });
    }

    private void PickFolder(List<string> paths, bool copy)
    {
        var folders = _files.Folders().Where(f => !paths.Any(p => f == p || f.StartsWith(p + "/"))).ToList();
        var list = new ListBox
        {
            ItemsSource = folders.Select(f => f.Length == 0 ? "un-cloud" : f).ToList(),
            SelectedIndex = 0,
            MaxHeight = 220,
        };
        _window.ShowDialog(
            Ui.Title(copy ? "Copy To" : "Move To"),
            list,
            Ui.Actions(
                Ui.Button("Cancel", _window.CloseDialog),
                Ui.Button(copy ? "Copy" : "Move", () =>
                {
                    var target = folders[Math.Max(list.SelectedIndex, 0)];
                    _window.CloseDialog();
                    Try(() =>
                    {
                        foreach (var path in paths)
                        {
                            if (copy) _files.Copy(path, target);
                            else _files.Move(path, target);
                        }
                    });
                }, "primary")));
    }

    private void ConfirmDelete(List<string> paths) => _window.ShowDialog(
        Ui.Title(paths.Count == 1 ? $"Delete {Path.GetFileName(paths[0])}?" : $"Delete {paths.Count} items?"),
        Ui.Paragraph("It moves to the trash, where you can restore it. Folders go with everything inside."),
        Ui.Actions(
            Ui.Button("Cancel", _window.CloseDialog, "primary"),
            Ui.Button("Delete", () =>
            {
                _window.Cue(Cloud.Core.Sounds.UiSound.Trash);
                _window.CloseDialog();
                Try(() => paths.ForEach(_files.Delete));
            }, "danger")));

    private void Properties(StorageEntry entry) => Try(() => _window.ShowDialog(
        Ui.Title(entry.Name),
        Ui.Paragraph("Location: " + _files.FullPath(entry.Path)),
        Ui.Paragraph("Type: " + (entry.IsFolder ? "Folder" : Path.GetExtension(entry.Name) + " file")),
        Ui.Paragraph(entry.IsFolder ? $"Items: {_files.List(entry.Path).Count}" : $"Size: {Size(entry.Size)} ({entry.Size:N0} bytes)"),
        Ui.Paragraph("Added: " + entry.Added.LocalDateTime.ToString("g")),
        Ui.Actions(Ui.Button("Close", _window.CloseDialog, "primary"))));

    private async Task Upload()
    {
        var picked = await _window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = true });
        await Import(picked.Select(f => f.TryGetLocalPath()));
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        _window.HideDropHint();
        _window.Cue(Cloud.Core.Sounds.UiSound.Drop);
        var items = e.DataTransfer.TryGetFiles()?.Select(f => f.TryGetLocalPath()).ToList();
        if (items is not null) await Import(items);
    }

    /// <summary>Copies files and whole folders from the computer into the open folder.</summary>
    private async Task Import(IEnumerable<string?> paths)
    {
        var target = _folder;
        try
        {
            foreach (var path in paths.OfType<string>().ToList())
                await Task.Run(() => ImportOne(path, target));
        }
        catch (Exception error)
        {
            Show(error);
        }
    }

    private async Task ImportOne(string source, string folder)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
        if (File.Exists(source))
        {
            await using var stream = File.OpenRead(source);
            await _files.AddAsync(folder, name, stream, total: stream.Length);
            return;
        }
        var directory = new DirectoryInfo(source);
        if (!directory.Exists || directory.LinkTarget is not null) return;
        // Importing the storage into itself would never end.
        var full = Path.GetFullPath(source) + Path.DirectorySeparatorChar;
        if ((_files.Root + Path.DirectorySeparatorChar).StartsWith(full, StringComparison.OrdinalIgnoreCase))
            throw new IOException("This folder contains the storage itself.");
        string created;
        try { created = _files.CreateFolder(folder, name); }
        catch (IOException) { created = folder.Length == 0 ? name : folder + "/" + name; } // merge into the existing one
        foreach (var child in directory.EnumerateFileSystemInfos().ToList())
            await ImportOne(child.FullName, created);
    }

    private async Task SaveAs(StorageEntry entry)
    {
        try
        {
            var target = await _window.StorageProvider.SaveFilePickerAsync(
                new FilePickerSaveOptions { SuggestedFileName = entry.Name });
            if (target is null) return;
            var source = _files.FullPath(entry.Path);
            if (string.Equals(target.TryGetLocalPath(), source, StringComparison.OrdinalIgnoreCase)) return;
            await using var from = File.OpenRead(source);
            await using var to = await target.OpenWriteAsync();
            await from.CopyToAsync(to);
        }
        catch (Exception error)
        {
            Show(error);
        }
    }

    internal async Task ChooseRoot()
    {
        var picked = await _window.StorageProvider.OpenFolderPickerAsync(
            new FolderPickerOpenOptions { Title = "Folder for un-cloud storage. Existing files stay where they are." });
        if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } root) return;
        Try(() =>
        {
            _folder = "";
            _files.SetRoot(root);
            _rememberRoot(root);
        });
    }

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception error) { Show(error); }
    }

    private void Show(Exception error)
    {
        _window.ShowDialog(
            Ui.Title("Something went wrong"),
            Ui.Paragraph(error.Message),
            Ui.Actions(Ui.Button("Close", _window.CloseDialog, "primary")));
        _window.Cue(Cloud.Core.Sounds.UiSound.Error);
    }

    private static string Size(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        for (; value >= 1024 && unit < units.Length - 1; unit++) value /= 1024;
        return unit == 0 ? $"{bytes} B" : $"{value:0.#} {units[unit]}";
    }
}

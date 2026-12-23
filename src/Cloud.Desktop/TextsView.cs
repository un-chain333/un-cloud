using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Cloud.Core.Sounds;
using Cloud.Core.Texts;

namespace Cloud.Desktop;

/// <summary>The Texts page: notes and links, mostly sent from phones.</summary>
internal sealed class TextsView : DockPanel
{
    private const string LinkIcon = "M10 13a5 5 0 0 0 7.5.5l3-3a5 5 0 0 0-7-7l-1.7 1.7 M14 11a5 5 0 0 0-7.5-.5l-3 3a5 5 0 0 0 7 7l1.7-1.7";
    private const string NoteIcon = "M8 2v4 M12 2v4 M16 2v4 M6 4h12a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M8 10h6 M8 14h8 M8 18h5";
    private const string CopyIcon = "M8 8h12v12H8z M4 16V4h12";
    private const string TrashIcon = "M3 6h18 M8 6V4h8v2 M6 6l1 14h10l1-14";
    private const string OpenIcon = "M14 4h6v6 M20 4l-9 9 M18 14v5a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1h5";

    private readonly MainWindow _window;
    private readonly TextStorage _texts;
    private readonly Func<string> _query;
    private readonly ContentControl _content = new();
    private readonly HashSet<Guid> _seen = [];
    private bool _loaded;

    public TextsView(MainWindow window, TextStorage texts, Func<string> query)
    {
        _window = window;
        _texts = texts;
        _query = query;
        // The same inset as the Files and Devices pages, so the toolbar and table line up with them.
        Margin = new Thickness(8, 8, 8, 0);

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 6) };
        toolbar.Children.Add(Ui.Button("New text", NewText, "primary"));
        toolbar.Children.Add(Ui.Button("Paste", () => _ = Paste()));
        SetDock(toolbar, Dock.Top);
        Children.Add(toolbar);
        Children.Add(new ScrollViewer { Content = _content });

        _texts.Changed += () => Dispatcher.UIThread.Post(Refresh);
        Refresh();
    }

    public void Refresh()
    {
        var items = _texts.List(_query());
        var arrived = items.Where(i => _seen.Add(i.Id) && _loaded && i.DeviceId is not null).ToList();
        _loaded = true;
        if (arrived.Count > 0)
        {
            _window.Cue(UiSound.Download);
            _window.Toast(arrived.Count == 1 ? $"New text from {arrived[0].From}" : $"{arrived.Count} new texts");
        }

        if (items.Count == 0)
        {
            var empty = Ui.Text(_query().Trim().Length > 0 ? "Nothing matches" : "Texts and links sent from your phone appear here", muted: true);
            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Margin = new Thickness(0, 80, 0, 0);
            _content.Content = empty;
            return;
        }

        var rows = new StackPanel();
        rows.Children.Add(new Border
        {
            Height = 32,
            CornerRadius = new CornerRadius(10),
            Background = Skin.Brush("Muted"),
            Margin = new Thickness(0, 0, 0, 4),
            Child = Cells(new Panel(), Ui.Text("Text", muted: true), Ui.Text("From", muted: true), Ui.Text("Added", muted: true), new Panel()),
        });
        foreach (var item in items) rows.Children.Add(Row(item));
        _content.Content = rows;
    }

    private static Grid Cells(params Control[] content)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("36,*,130,140,88") };
        for (var i = 0; i < content.Length; i++)
        {
            Grid.SetColumn(content[i], i);
            grid.Children.Add(content[i]);
        }
        return grid;
    }

    private Control Row(TextItem item)
    {
        var icon = Ui.Icon(item.Kind == TextKind.Link ? LinkIcon : NoteIcon, color: "#A0A0A0");
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        var preview = Ui.Text(item.Content.ReplaceLineEndings(" "), size: 13);
        preview.FontWeight = FontWeight.Medium;
        preview.Margin = new Thickness(0, 0, 12, 0);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Right };
        if (item.Kind == TextKind.Link) actions.Children.Add(IconButton(OpenIcon, "Open in browser", () => OpenLink(item)));
        actions.Children.Add(IconButton(CopyIcon, "Copy", () => _ = Copy(item.Content)));
        actions.Children.Add(IconButton(TrashIcon, "Delete", () => ConfirmDelete(item)));

        var row = new Border
        {
            Child = Cells(icon, preview, Ui.Text(item.From, muted: true),
                Ui.Text(item.Added.LocalDateTime.ToString("g"), muted: true), actions),
        };
        row.Classes.Add("row");
        row.DoubleTapped += (_, _) => Show(item);
        return row;
    }

    private static Button IconButton(string icon, string tip, Action click)
    {
        var button = new Button { Content = Ui.Icon(icon, 13, "#A0A0A0"), Width = 26, Height = 26, MinWidth = 26 };
        button.Classes.Add("ghost");
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    private async Task Copy(string text)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(text);
        _window.Cue(UiSound.Copy);
        _window.Toast("Copied");
    }

    private async Task Paste()
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        var text = await clipboard.TryGetTextAsync();
        if (string.IsNullOrWhiteSpace(text)) _window.Toast("The clipboard has no text");
        else Save(text);
    }

    private void Save(string text)
    {
        try
        {
            _texts.Add(text, "This computer");
            _window.Cue(UiSound.Success);
        }
        catch (Exception e) when (e is ArgumentException or IOException)
        {
            _window.ShowDialog(
                Ui.Title("Could not save"),
                Ui.Paragraph(e.Message),
                Ui.Actions(Ui.Button("Close", _window.CloseDialog, "primary")));
            _window.Cue(UiSound.Error);
        }
    }

    private void NewText()
    {
        var input = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Height = 140,
            MaxLength = TextStorage.MaxLength,
            PlaceholderText = "Write a note or paste a link...",
        };
        _window.ShowDialog(
            Ui.Title("New text"),
            input,
            Ui.Actions(
                Ui.Button("Cancel", _window.CloseDialog),
                Ui.Button("Save", () => { _window.CloseDialog(); Save(input.Text ?? ""); }, "primary")));
        Dispatcher.UIThread.Post(() => input.Focus());
    }

    private void Show(TextItem item)
    {
        var body = new TextBox
        {
            Text = item.Content,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 220,
        };
        var buttons = new List<Control> { Ui.Button("Close", _window.CloseDialog), Ui.Button("Copy", () => _ = Copy(item.Content)) };
        if (item.Kind == TextKind.Link) buttons.Add(Ui.Button("Open", () => OpenLink(item), "primary"));
        _window.ShowDialog(
            Ui.Title(item.Kind == TextKind.Link ? "Link" : "Text"),
            Ui.Paragraph($"From {item.From}, {item.Added.LocalDateTime:g}"),
            body,
            Ui.Actions([.. buttons]));
    }

    private void OpenLink(TextItem item)
    {
        // Only addresses the server recognised as http or https ever get here.
        try { Process.Start(new ProcessStartInfo(item.Content) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _window.Toast("Could not open the link");
        }
    }

    private void ConfirmDelete(TextItem item) => _window.ShowDialog(
        Ui.Title("Delete this text?"),
        Ui.Paragraph(item.Content.Length > 120 ? item.Content[..120] + "…" : item.Content),
        Ui.Actions(
            Ui.Button("Cancel", _window.CloseDialog, "primary"),
            Ui.Button("Delete", () =>
            {
                _window.Cue(UiSound.Trash);
                _window.CloseDialog();
                _texts.Delete(item.Id);
            }, "danger")));
}

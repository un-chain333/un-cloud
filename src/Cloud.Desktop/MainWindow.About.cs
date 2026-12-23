// Layout after Donut Browser (components/about-dialog.tsx), (C) 2025 zhom, AGPL-3.0.

using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Cloud.Desktop;

/// <summary>The About window: version, update check, diagnostics and links.</summary>
public partial class MainWindow
{
    private const string LatestRelease = "https://api.github.com/repos/un-chain333/un-cloud/releases/latest";
    private const string ArrowOut = "M7 17L17 7 M7 7h10v10";
    private const string ArrowLeft = "M19 12H5 M12 19l-7-7 7-7";
    private const string ArrowUp = "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0z M16 12l-4-4-4 4 M12 16V8";
    private const string CircleCheck = "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0z M9 12l2 2 4-4";
    private const string CircleAlert = "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0z M12 8v4 M12 16h.01";
    private const string Bug = "M8 9a4 4 0 0 1 8 0v6a4 4 0 0 1-8 0z M9 6L7 4 M15 6l2-2 M8 13H3 M21 13h-5 M8 17l-4 3 M16 17l4 3 M8 10L4 7 M16 10l4-3";
    private const string Scales = "M12 3v18 M7 21h10 M3 7h18 M6 7l-3 7a3 3 0 0 0 6 0z M18 7l-3 7a3 3 0 0 0 6 0z";
    private const string Globe = "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0z M2 12h20 M12 2a15 15 0 0 1 0 20 15 15 0 0 1 0-20z";
    private const string GitHub = "M9 19c-4 1.5-4-2-6-2.5 M15 22v-3.5c0-1 .1-1.4-.5-2 2.8-.3 5.5-1.4 5.5-6a4.6 4.6 0 0 0-1.3-3.2 4.2 4.2 0 0 0-.1-3.2s-1.1-.3-3.5 1.3a12 12 0 0 0-6.2 0C6.5 3.800 5.4 4.1 5.4 4.1a4.2 4.2 0 0 0-.1 3.2A4.6 4.6 0 0 0 4 10.5c0 4.6 2.7 5.7 5.5 6-.6.6-.6 1.2-.5 2V22";

    private enum UpdateState { Unchecked, Checking, Current, Newer, Failed }

    private void ShowAbout()
    {
        var logo = new Image { Width = 36, Height = 36, Source = new Bitmap(AssetLoader.Open(new Uri("avares://un-cloud/Assets/icon.png"))) };
        var tile = Ui.Tile(logo, 56, 16);
        tile.Background = Skin.Veil(0x0D);
        tile.VerticalAlignment = VerticalAlignment.Top;

        var name = Ui.Title("un-cloud");
        name.FontSize = 18;
        var about = new StackPanel { Spacing = 4 };
        about.Children.AddRange([name, Ui.Text($"v{AppInfo.Version} · Stable · {AppInfo.System}", muted: true),
            LinkButton("What's new", AppInfo.Repository + "/releases")]);

        var close = new Button { Content = Ui.Icon(Ui.Close, color: "#A0A0A0"), Width = 28, VerticalAlignment = VerticalAlignment.Top };
        close.Classes.Add("quiet");
        close.Padding = new Thickness(0);
        close.Click += (_, _) => CloseDialog();

        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,16,*,Auto") };
        Grid.SetColumn(about, 2);
        Grid.SetColumn(close, 3);
        head.Children.AddRange([tile, about, close]);

        // Diagnostics on the left, help on the right.
        var runtime = Environment.Version.ToString();
        var toolkit = typeof(Application).Assembly.GetName().Version?.ToString(3) ?? "?";
        var facts = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,16,*"), RowDefinitions = new RowDefinitions("20,20,20") };
        var rows = new (string Label, string Value)[] { (".NET", runtime), ("Avalonia", toolkit), ("System", AppInfo.System) };
        for (var i = 0; i < rows.Length; i++)
        {
            var label = Ui.Text(rows[i].Label, muted: true);
            var value = Ui.Text(rows[i].Value);
            value.FontFamily = Ui.Mono;
            Grid.SetRow(label, i);
            Grid.SetRow(value, i);
            Grid.SetColumn(value, 2);
            facts.Children.AddRange([label, value]);
        }

        var copy = new Button { Content = Ui.IconText(Ui.Copy, "Copy details") };
        copy.Classes.Add("soft");
        copy.Click += async (_, _) =>
        {
            _ = Clipboard?.SetTextAsync($"{AppInfo.Line}\n.NET {runtime}\nAvalonia {toolkit}");
            Cue(Cloud.Core.Sounds.UiSound.Copy);
            copy.Content = Ui.IconText(Ui.Check, "Copied", "#61C554");
            await Task.Delay(1500);
            copy.Content = Ui.IconText(Ui.Copy, "Copy details");
        };
        var folder = new Button { Content = Ui.IconText(Ui.FolderOpen, "Data folder") };
        folder.Classes.Add("quiet");
        folder.Click += (_, _) => OpenExternal(DataDirectory);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        buttons.Children.AddRange([copy, folder]);

        var diagnostics = new StackPanel { Spacing = 8 };
        diagnostics.Children.AddRange([SectionLabel("DIAGNOSTICS"), facts, buttons]);

        var label2 = SectionLabel("HELP");
        label2.Margin = new Thickness(8, 4, 8, 4);
        var help = new StackPanel { Spacing = 2 };
        help.Children.AddRange([
            label2,
            HelpItem(Bug, "Report a bug", true, () => OpenExternal(AppInfo.Repository + "/issues/new")),
            HelpItem(Ui.Keyboard, "Keyboard shortcuts", false, ShowShortcuts),
            HelpItem(Scales, "Licenses", false, ShowLicenses),
            HelpItem(Globe, "Website", true, () => OpenExternal(AppInfo.Repository)),
        ]);

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("1.1*,16,*") };
        var left = Box(diagnostics);
        left.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(help, 2);
        columns.Children.AddRange([left, help]);

        var source = LinkButton("Source code", AppInfo.Repository, GitHub);
        source.HorizontalAlignment = HorizontalAlignment.Right;
        var footer = new Border
        {
            BorderBrush = Skin.Brush("Border"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(0, 8, 0, 0),
            Child = source,
        };

        ShowDialog(head, UpdateRow(), columns, footer);
        DialogBox.Width = 600;
    }

    /// <summary>The update state on a quiet strip, with the one action that makes sense.</summary>
    private Control UpdateRow()
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("16,12,*,Auto") };

        void Show(UpdateState state, string text)
        {
            var (icon, color) = state switch
            {
                UpdateState.Current => (CircleCheck, "#61C554"),
                UpdateState.Newer => (ArrowUp, "#FFFFFF"),
                UpdateState.Failed => (CircleAlert, "#A0A0A0"),
                _ => (Ui.Info, "#A0A0A0"),
            };
            var mark = Ui.Icon(icon, 16, color);
            var message = Ui.Text(text, size: 13);
            var action = new Button
            {
                Content = state switch
                {
                    UpdateState.Unchecked => "Check for updates",
                    UpdateState.Newer => "Download",
                    UpdateState.Failed => "Retry",
                    _ => "Check again",
                },
                IsVisible = state != UpdateState.Checking,
            };
            action.Classes.Add(state == UpdateState.Newer ? "primary" : "soft");
            action.Click += async (_, _) =>
            {
                if (state == UpdateState.Newer)
                {
                    OpenExternal(AppInfo.Repository + "/releases/latest");
                    return;
                }
                Show(UpdateState.Checking, "Checking for updates...");
                var (next, result) = await CheckForUpdates();
                Show(next, result);
            };
            Grid.SetColumn(message, 2);
            Grid.SetColumn(action, 3);
            line.Children.Clear();
            line.Children.AddRange([mark, message, action]);
        }

        Show(UpdateState.Unchecked, "Updates not checked yet");
        var strip = Box(line);
        strip.Padding = new Thickness(12, 8, 8, 8);
        strip.MinHeight = 48;
        return strip;
    }

    private static Border Box(Control child) => new()
    {
        Child = child,
        Padding = new Thickness(12),
        CornerRadius = new CornerRadius(8),
        Background = Skin.Veil(0x09),
    };

    private static TextBlock SectionLabel(string text)
    {
        var label = Ui.Text(text, muted: true, size: 11);
        label.FontWeight = FontWeight.Medium;
        label.LetterSpacing = 0.5;
        return label;
    }

    private Button HelpItem(string icon, string text, bool external, Action click)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("14,10,*,Auto") };
        var label = Ui.Text(text, size: 13);
        Grid.SetColumn(label, 2);
        line.Children.AddRange([Ui.Icon(icon, 14, "#A0A0A0"), label]);
        if (external)
        {
            var arrow = Ui.Icon(ArrowOut, 12, "#A0A0A0");
            Grid.SetColumn(arrow, 3);
            line.Children.Add(arrow);
        }
        var button = new Button { Content = line };
        button.Classes.Add("item");
        button.Click += (_, _) => click();
        return button;
    }

    private Button LinkButton(string text, string address, string? icon = null)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        if (icon is not null) line.Children.Add(Ui.Icon(icon, 13, "#A0A0A0"));
        line.Children.AddRange([Ui.Text(text, muted: true), Ui.Icon(ArrowOut, 11, "#A0A0A0")]);
        var button = new Button { Content = line, Height = 22, HorizontalAlignment = HorizontalAlignment.Left };
        button.Classes.Add("quiet");
        button.Padding = new Thickness(0);
        button.Click += (_, _) => OpenExternal(address);
        return button;
    }

    private void OpenExternal(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Toast("Could not open it");
        }
    }

    /// <summary>Asks GitHub for the newest release. Only runs when the button is pressed.</summary>
    private static async Task<(UpdateState State, string Text)> CheckForUpdates()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("un-cloud/" + AppInfo.Version);
            using var response = await http.GetAsync(LatestRelease);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return (UpdateState.Current, "No releases published yet");
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var tag = json.RootElement.GetProperty("tag_name").GetString()?.TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var latest)) return (UpdateState.Failed, "Could not read the latest version");
            return latest > Version.Parse(AppInfo.Version)
                ? (UpdateState.Newer, $"Version {tag} is available")
                : (UpdateState.Current, "You're up to date");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            return (UpdateState.Failed, "Could not check. Is there an internet connection?");
        }
    }

    /// <summary>The top of a page inside About: back and its title.</summary>
    private Control BackHeader(string title)
    {
        var back = new Button { Content = Ui.Icon(ArrowLeft, 16, "#A0A0A0"), Width = 28 };
        back.Classes.Add("quiet");
        back.Padding = new Thickness(0);
        back.Click += (_, _) => ShowAbout();
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.AddRange([back, Ui.Title(title)]);
        return header;
    }

    private void ShowShortcuts()
    {
        Control Shortcut(string text, params string[] keys)
        {
            var caps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            foreach (var key in keys)
            {
                var cap = Ui.Text(key, muted: true, size: 11);
                cap.FontFamily = Ui.Mono;
                caps.Children.Add(new Border
                {
                    Padding = new Thickness(6, 2),
                    CornerRadius = new CornerRadius(4),
                    Background = Skin.Veil(0x14),
                    Child = cap,
                });
            }
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(4, 2) };
            line.Children.Add(Ui.Text(text, size: 13));
            Grid.SetColumn(caps, 1);
            line.Children.Add(caps);
            return line;
        }

        ShowDialog(
            BackHeader("Keyboard shortcuts"),
            Shortcut("Close a dialog", "Esc"),
            Shortcut("Move between controls", "Tab", "Shift+Tab"),
            Shortcut("Press the selected button", "Enter", "Space"),
            Shortcut("Save a new name", "Enter"));
        DialogBox.Width = 480;
    }

    private void ShowLicenses()
    {
        var licenses = new (string Name, string License)[]
        {
            ("Avalonia", "MIT"),
            ("QRCoder", "MIT"),
            ("Geist font (Vercel)", "OFL-1.1"),
            ("Icons in the style of Lucide", "ISC"),
            ("Sounds, themes and layouts from Donut Browser, (C) 2025 zhom", "AGPL-3.0"),
        };
        var list = new StackPanel { Spacing = 2 };
        void Fill(string query)
        {
            list.Children.Clear();
            foreach (var (name, license) in licenses.Where(l => (l.Name + " " + l.License).Contains(query, StringComparison.OrdinalIgnoreCase)))
            {
                var title = Ui.Paragraph(name);
                title.Foreground = Skin.Brush("Foreground");
                var code = Ui.Text(license, muted: true, size: 11);
                code.FontFamily = Ui.Mono;
                var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,Auto"), Margin = new Thickness(8, 6) };
                Grid.SetColumn(code, 2);
                line.Children.AddRange([title, code]);
                var row = new Border { Child = line };
                row.Classes.Add("row");
                list.Children.Add(row);
            }
            if (list.Children.Count == 0) list.Children.Add(Ui.Text("No matching licenses", muted: true));
        }

        var search = new TextBox { PlaceholderText = "Search licenses" };
        search.Classes.Add("soft");
        search.InnerLeftContent = new Border { Padding = new Thickness(10, 0, 0, 0), Child = Ui.Icon(Ui.Search, color: "#A0A0A0") };
        search.TextChanged += (_, _) => Fill(search.Text?.Trim() ?? "");
        Fill("");

        ShowDialog(BackHeader("Licenses"), search, list);
        DialogBox.Width = 560;
    }
}

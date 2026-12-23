using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Cloud.Core.Devices;
using Cloud.Server;
using QRCoder;

namespace Cloud.Desktop;

public partial class MainWindow : Window
{
    internal static readonly string DataDirectory = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Cloud");

    private CloudServer? _server;
    private FilesView? _files;
    /// <summary>Rail buttons of the file sections; the null category is "All files".</summary>
    private readonly List<(FileCategory? Category, Button Button)> _sections = [];
    /// <summary>Set while the Add Device dialog is open.</summary>
    private DispatcherTimer? _pairingTimer;

    public MainWindow()
    {
        InitializeComponent();

        HelpButton.Content = Ui.Icon(Ui.Help, color: "#A0A0A0");
        NewButton.Content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            Children = { Ui.Icon(Ui.Plus, color: "#070707"), new TextBlock { Text = "New", Foreground = Skin.Brush("PrimaryFg") } },
        };
        DevicesRail.Child = Ui.Icon(Ui.Monitor);
        ToolTip.SetTip(NewButton, "Add Device");
        ToolTip.SetTip(HelpButton, "Help");
        ToolTip.SetTip(DevicesRail, "Devices");
        DevicesRail.PointerPressed += (_, _) => ShowPage(files: false);
        AddSection(null, "All", FileKinds.AllIcon);
        foreach (var category in Enum.GetValues<FileCategory>())
        {
            var (title, icon) = FileKinds.Section(category);
            AddSection(category, title, icon);
        }
        Search.InnerLeftContent = new Border
        {
            Padding = new Avalonia.Thickness(10, 0, 0, 0),
            Child = Ui.Icon(Ui.Search, color: "#A0A0A0"),
        };
        TableHeader.Child = Ui.Columns(
            new Panel(), Header_("Name"), Header_("OS"), Header_("IP address"),
            Header_("Status"), Header_("Last activity"), new Panel());

        // On the Files page uploading has its own button, so New belongs to devices.
        NewButton.Click += (_, _) => ShowPairing();
        DevicesTab.PointerPressed += (_, e) => { e.Handled = true; ShowPage(files: false); };
        FilesTab.PointerPressed += (_, e) => { e.Handled = true; ShowPage(files: true); };
        EmptyButton.Click += (_, _) => ShowPairing();
        HelpButton.Click += (_, _) => ShowHelp();
        Search.TextChanged += (_, _) => { Render(); _files?.Refresh(); _texts?.Refresh(); (_extraPage as ShelfView)?.Refresh(); };
        Header.PointerPressed += DragWindow;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) CloseDialog(); };
        Highlight(files: false, null);
        Opened += OnOpened;
        Closing += OnClosing;
        InitEffects();
        InitChrome();
        InitBackground();
        InitScale();
        Render();
    }

    private static TextBlock Header_(string text) => Ui.Text(text, muted: true);

    private void UpdateFileCount()
    {
        try { FileCount.Text = _server?.Files.Search("").Count(e => !e.IsFolder).ToString() ?? "0"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        try
        {
            var options = new CloudServerOptions(DataDirectory, FilesDirectory: StorageRoot());
            _server = await Task.Run(() => CloudServer.StartAsync(options));
            _files = new FilesView(this, _server.Files, () => Search.Text ?? "",
                root => File.WriteAllText(RootSetting, root));
            _files.CategoryLeft += () => Highlight(files: true, null);
            FilesPage.Content = _files;
            _texts = new TextsView(this, _server.Texts, () => Search.Text ?? "");
            _server.Files.Changed += () => Dispatcher.UIThread.Post(UpdateFileCount);
            UpdateFileCount();
            _server.Files.TransferChanged += t => Dispatcher.UIThread.Post(() => ShowTransfer(t));
            _server.Devices.Changed += () => Dispatcher.UIThread.Post(OnDevicesChanged);
            Render();
        }
        catch (Exception error)
        {
            Log(error);
            ShowDialog(
                Ui.Title("The server did not start"),
                Ui.Paragraph("Port 5443 may be in use. Close Cloud.Host or another copy of un-cloud and start again."),
                Ui.Paragraph(error.Message),
                Ui.Actions(Ui.Button("Quit", Close, "primary")));
        }
    }

    private static string RootSetting => System.IO.Path.Combine(DataDirectory, "storage.txt");

    /// <summary>The folder the user chose, or Documents\Cloud Storage.</summary>
    private static string StorageRoot()
    {
        var saved = File.Exists(RootSetting) ? File.ReadAllText(RootSetting).Trim() : "";
        return Directory.Exists(saved)
            ? saved
            : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Cloud Storage");
    }

    private void AddSection(FileCategory? category, string title, string icon)
    {
        var button = new Button { Content = Ui.Icon(icon), Width = 28, HorizontalAlignment = HorizontalAlignment.Center };
        button.Classes.Add("ghost");
        button.Click += (_, _) => ShowPage(files: true, category);
        ToolTip.SetTip(button, title);
        Rail.Children.Add(button);
        _sections.Add((category, button));
    }

    private void Highlight(bool files, FileCategory? category)
    {
        var active = Skin.Veil(0x14);
        DevicesRail.Background = files ? Brushes.Transparent : active;
        SetMark(DevicesRail, !files);
        foreach (var section in _sections)
        {
            var on = files && section.Category == category;
            section.Button.Background = on ? active : Brushes.Transparent;
            SetMark(section.Button, on);
        }
    }

    private void ShowPage(bool files, FileCategory? category = null)
    {
        HideSettings();
        Highlight(files, category);
        DevicesPage.IsVisible = !files;
        DevicesUnderline.IsVisible = !files;
        NewButton.IsVisible = !files;
        FilesPage.IsVisible = files;
        FilesUnderline.IsVisible = files;
        Search.PlaceholderText = files ? "Search files..." : "Search devices...";
        Search.Text = "";
        if (files) _files?.ShowCategory(category);
        AnimatePage(files);
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (InterceptClose(e))
        {
            e.Cancel = true;
            return;
        }
        if (_server is { } server)
            Task.Run(() => server.DisposeAsync().AsTask()).Wait(TimeSpan.FromSeconds(4));
        _server = null;
    }

    private void DragWindow(object? sender, PointerPressedEventArgs e)
    {
        // Only the empty parts of the header move the window, never its controls.
        if (e.Source is not (Border or Grid or StackPanel) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) ToggleMaximize();
        else BeginMoveDrag(e);
    }

    private void OnDevicesChanged()
    {
        Render();
        // A phone that has just scanned the code is confirmed in the same dialog.
        if (_pairingTimer is null || _server is null) return;
        var pending = _server.Devices.List().LastOrDefault(v => v.Status == DeviceStatus.WaitingForApproval);
        if (pending is null) return;
        Cue(Cloud.Core.Sounds.UiSound.Attention);
        ShowApproval(pending.Device);
    }

    private void Render()
    {
        var all = _server?.Devices.List() ?? [];
        var query = Search.Text?.Trim() ?? "";
        var shown = all.Where(v => query.Length == 0 || new[]
            {
                v.Device.DisplayName, v.Device.SystemName, v.Device.OperatingSystem, AppSettings.Current.HideDeviceIps ? "" : v.Device.IpAddress, StatusText(v.Status),
            }.Any(value => value.Contains(query, StringComparison.OrdinalIgnoreCase))).ToList();

        DeviceCount.Text = all.Count.ToString();
        Rows.Children.Clear();
        Rows.Children.AddRange(shown.Select(Row));
        Empty.IsVisible = shown.Count == 0;
        EmptyText.Text = all.Count == 0 ? "No devices yet" : "No devices match";
        EmptyButton.IsVisible = all.Count == 0;
    }

    private Control Row(DeviceView view)
    {
        var device = view.Device;
        var row = new Border { ContextMenu = Menu(view) };
        row.Classes.Add("row");

        var more = new Button { Content = Ui.Icon(Ui.More, color: "#A0A0A0") };
        more.Classes.Add("ghost");
        more.Click += (_, _) => row.ContextMenu!.Open(row);

        Control status;
        if (view.Status == DeviceStatus.WaitingForApproval)
        {
            status = Ui.Button("Approve " + device.ConfirmationCode, () => ShowApproval(device), "primary");
            status.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            var text = Ui.Text(StatusText(view.Status));
            text.Foreground = Skin.Brush(view.Status == DeviceStatus.Online ? "Success" : "MutedFg");
            status = text;
        }

        var name = Ui.Text(device.DisplayName, size: 14);
        name.FontWeight = FontWeight.Medium;
        row.Child = Ui.Columns(
            Ui.Icon(Ui.KindIcon(device.Kind)),
            name,
            Ui.Text(device.OperatingSystem, muted: true),
            new SpoilerControl
            {
                Key = device.Id.ToString(),
                Content = Ui.Text(device.IpAddress, muted: true),
                Foreground = Skin.Brush("MutedFg"),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            },
            status,
            Ui.Text(device.LastActivity.LocalDateTime.ToString("g"), muted: true),
            more);
        row.DoubleTapped += (_, _) => ShowInformation(view);
        return row;
    }

    private ContextMenu Menu(DeviceView view)
    {
        var id = view.Device.Id;
        var menu = new ContextMenu();

        void Add(string text, Action click, bool enabled = true)
        {
            var item = new MenuItem { Header = text, IsEnabled = enabled };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }

        Add("Rename Device", () => ShowRename(view.Device));
        Add("Device Information", () => ShowInformation(view));
        Add("Disconnect", () => _server?.Devices.Disconnect(id), view.Status == DeviceStatus.Online);
        menu.Items.Add(new Separator());
        Add("Remove Device", () => ShowRemove(view.Device));
        return menu;
    }

    private static string StatusText(DeviceStatus status) =>
        status == DeviceStatus.WaitingForApproval ? "Waiting for approval" : status.ToString();

    // ---- Dialogs ----

    internal void ShowDialog(params Control[] content)
    {
        _pairingTimer?.Stop();
        _pairingTimer = null;
        DialogContent.Children.Clear();
        DialogContent.Children.AddRange(content);
        DialogBox.Width = 380; // About asks for more after this
        OpenOverlay();
    }

    internal void CloseDialog()
    {
        _pairingTimer?.Stop();
        _pairingTimer = null;
        CloseOverlay();
    }

    private void ShowPairing()
    {
        if (_server is null) return;
        var (link, expires) = _server.CreatePairingLink();

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(link.ToString(), QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8);
        var image = new Image
        {
            Source = new Bitmap(new MemoryStream(png)),
            Width = 200,
            Height = 200,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var countdown = Ui.Text("", muted: true);

        ShowDialog(
            Ui.Title("Add Device"),
            Ui.Paragraph("Scan with the phone camera. The phone must be on the same Wi-Fi network. Its browser will warn about the local certificate once."),
            image,
            countdown,
            Ui.Actions(
                Ui.Button("Copy link", () => _ = Clipboard?.SetTextAsync(link.ToString())),
                Ui.Button("New code", ShowPairing),
                Ui.Button("Close", CloseDialog, "primary")));

        void Tick()
        {
            var left = expires - DateTimeOffset.UtcNow;
            image.IsVisible = left > TimeSpan.Zero;
            countdown.Text = left > TimeSpan.Zero ? $"Expires in {left:m\\:ss}" : "The code has expired. Press New code.";
        }

        _pairingTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _pairingTimer.Tick += (_, _) => Tick();
        _pairingTimer.Start();
        Tick();
    }

    private void ShowApproval(Device device)
    {
        var code = Ui.Text(device.ConfirmationCode, size: 32);
        code.HorizontalAlignment = HorizontalAlignment.Center;
        code.LetterSpacing = 6;
        ShowDialog(
            Ui.Title($"Approve {device.DisplayName}?"),
            Ui.Paragraph($"{device.OperatingSystem}, {device.IpAddress}. Approve only if the phone shows the same code."),
            code,
            Ui.Actions(
                Ui.Button("Reject", () => { _server?.Devices.Remove(device.Id); CloseDialog(); }, "danger"),
                Ui.Button("Approve", () => { _server?.Devices.Approve(device.Id); Cue(Cloud.Core.Sounds.UiSound.Success); CloseDialog(); }, "primary")));
    }

    private void ShowRename(Device device)
    {
        var input = new TextBox { Text = device.DisplayName, MaxLength = DeviceManager.MaxNameLength };

        void Save()
        {
            _server?.Devices.Rename(device.Id, input.Text);
            CloseDialog();
        }

        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        ShowDialog(
            Ui.Title("Rename Device"),
            Ui.Paragraph($"System name: {device.SystemName}. Leave empty to use it."),
            input,
            Ui.Actions(Ui.Button("Cancel", CloseDialog), Ui.Button("Save", Save, "primary")));
        Dispatcher.UIThread.Post(() => { input.Focus(); input.SelectAll(); });
    }

    private void ShowInformation(DeviceView view)
    {
        var d = view.Device;
        var rows = new (string, string)[]
        {
            ("System name", d.SystemName),
            ("Type", d.Kind.ToString()),
            ("Operating system", d.OperatingSystem),
            ("IP address", d.IpAddress),
            ("Status", StatusText(view.Status)),
            ("Added", d.CreatedAt.LocalDateTime.ToString("g")),
            ("Last activity", d.LastActivity.LocalDateTime.ToString("g")),
        };
        var lines = rows.Select(r =>
        {
            var value = Ui.Text(r.Item2);
            value.HorizontalAlignment = HorizontalAlignment.Right;
            // Hidden like in the list, but here a click does not open it.
            Control shown = r.Item1 == "IP address"
                ? new SpoilerControl
                {
                    Content = value,
                    Foreground = Skin.Brush("MutedFg"),
                    CanReveal = false,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                }
                : value;
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("130,*") };
            Grid.SetColumn(shown, 1);
            line.Children.Add(Ui.Text(r.Item1, muted: true));
            line.Children.Add(shown);
            return (Control)line;
        });
        ShowDialog([Ui.Title(d.DisplayName), .. lines, Ui.Actions(
            Ui.Button("Show QR", () => ShowOpenQr(() => ShowInformation(view))),
            Ui.Button("Close", CloseDialog, "primary"))]);
    }

    private void ShowRemove(Device device) => ShowDialog(
        Ui.Title($"Remove {device.DisplayName}?"),
        Ui.Paragraph("Its access is revoked at once. To connect again it has to be paired anew."),
        Ui.Actions(
            Ui.Button("Cancel", CloseDialog),
            Ui.Button("Remove", () => { _server?.Devices.Remove(device.Id); CloseDialog(); }, "danger")));

    private void ShowHelp() => ShowDialog(
        Ui.Title("Help"),
        Ui.Paragraph("1. Press New and scan the code with your phone."),
        Ui.Paragraph("2. Compare the six digits and press Approve."),
        Ui.Paragraph("3. Right-click a device to rename, disconnect or remove it."),
        Ui.Paragraph("If the phone cannot open the page, allow un-cloud on private networks in Windows Firewall."),
        Ui.Actions(Ui.Button("Close", CloseDialog, "primary")));

    private static void Log(Exception error)
    {
        Directory.CreateDirectory(DataDirectory);
        File.AppendAllText(System.IO.Path.Combine(DataDirectory, "desktop.log"), $"{DateTimeOffset.Now:O} {error}{Environment.NewLine}");
    }
}

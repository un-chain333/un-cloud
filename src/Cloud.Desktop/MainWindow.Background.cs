using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using QRCoder;

namespace Cloud.Desktop;

/// <summary>Staying alive in the tray, so phones can reach the computer with the window closed.</summary>
public partial class MainWindow
{
    private const string CloseGlyph = "M18 6L6 18 M6 6l12 12";

    private bool _quitting;

    private void InitBackground()
    {
        if (AppSettings.Current.StartWithWindows) AppSettings.Current.ApplyAutostart();
        if (!Program.Background) return;
        // Started by Windows: no window, only the tray icon. The window must open once to start the server.
        WindowState = WindowState.Minimized;
        ShowInTaskbar = false;
        Opened += (_, _) => Hide();
    }

    /// <summary>Shows the window again from the tray or when a second copy is started.</summary>
    internal void Reveal()
    {
        ShowInTaskbar = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    /// <summary>Really closes the app. The window's own close button may only hide it.</summary>
    internal void Quit()
    {
        _quitting = true;
        Close();
    }

    /// <summary>Handles the close button. True means the window must stay open or only hide.</summary>
    private bool InterceptClose(WindowClosingEventArgs e)
    {
        if (_quitting || e.CloseReason != WindowCloseReason.WindowClosing) return false;
        var app = AppSettings.Current;
        if (app.AskOnClose)
        {
            ShowCloseDialog();
            return true;
        }
        if (!app.KeepRunning) return false;
        Hide();
        return true;
    }

    private void ShowCloseDialog()
    {
        var close = new Button { Content = Ui.Icon(CloseGlyph, 14, "#A0A0A0"), VerticalAlignment = VerticalAlignment.Top };
        close.Classes.Add("ghost");
        close.Click += (_, _) => CloseDialog();
        var title = Ui.Title("Close un-cloud?");
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(close, 1);
        head.Children.AddRange([title, close]);

        var remember = new CheckBox();
        var label = Ui.Text("Don't ask again", muted: true);
        label.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);
        label.PointerPressed += (_, _) => remember.IsChecked = remember.IsChecked != true;
        var ask = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        ask.Children.AddRange([remember, label]);

        void Choose(bool toTray)
        {
            if (remember.IsChecked == true)
            {
                AppSettings.Current.AskOnClose = false;
                AppSettings.Current.KeepRunning = toTray;
                AppSettings.Current.Save();
            }
            CloseDialog();
            if (toTray) Hide();
            else Quit();
        }

        ShowDialog(
            head,
            Ui.Paragraph("Would you like to send the app to the system tray or quit? Phones can still send files and texts while it runs in the tray."),
            ask,
            Ui.Actions(
                Ui.Button("Minimize to Tray", () => Choose(true)),
                Ui.Button("Quit", () => Choose(false), "destructive")));
    }

    /// <summary>A code with the plain address, for a phone that is already paired and has no shortcut.</summary>
    internal void ShowOpenQr(Action? back = null)
    {
        if (_server is null) return;
        var link = _server.OpenLink();

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(link.ToString(), QRCodeGenerator.ECCLevel.M);
        var image = new Image
        {
            Source = new Bitmap(new MemoryStream(new PngByteQRCode(data).GetGraphic(8))),
            Width = 200,
            Height = 200,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        ShowDialog(
            Ui.Title("Open on phone"),
            Ui.Paragraph("Scan with a phone that is already added, for example if you did not make a shortcut. To add a new phone use New, then Add Device."),
            image,
            Ui.Text(link.ToString(), muted: true),
            Ui.Actions(
                back is null ? (Control)new Panel() : Ui.Button("Back", back),
                Ui.Button("Copy link", () => _ = Clipboard?.SetTextAsync(link.ToString())),
                Ui.Button("Close", CloseDialog, "primary")));
    }
}

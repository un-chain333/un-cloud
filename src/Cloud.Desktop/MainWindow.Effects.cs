using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Cloud.Core.Files;
using Cloud.Core.Sounds;

namespace Cloud.Desktop;

/// <summary>Sounds, their settings, transfer cards, the drop hint and dialog motion.</summary>
public partial class MainWindow
{
    private const string Check = "M20 6L9 17l-5-5";
    private const string Cross = "M18 6L6 18 M6 6l12 12";

    private sealed record Card(Border Root, ContentControl Mark, TextBlock Status, ProgressBar Bar);

    private readonly SoundPlayer _sounds = new(DataDirectory);
    private readonly StackPanel _toasts = new()
    {
        Width = 260,
        Spacing = 8,
        Margin = new Thickness(16),
        HorizontalAlignment = HorizontalAlignment.Right,
        VerticalAlignment = VerticalAlignment.Bottom,
    };
    private readonly Dictionary<Guid, Card> _cards = [];
    private Border? _dropHint;
    private DispatcherTimer? _dropTimer;
    private long _lastCue;
    private int _dialogGeneration;

    private void InitEffects()
    {
        if (Motion.Enabled) Classes.Add("motion");
        ((Grid)Content!).Children.Add(_toasts);

        // Every press ticks, unless that press has already made its own sound.
        AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (Environment.TickCount64 - _lastCue < 80) return;
            _sounds.Play(e.Source is ToggleButton toggle
                ? toggle.IsChecked == true ? UiSound.ToggleOn : UiSound.ToggleOff
                : UiSound.Tap);
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(MenuItem.ClickEvent, (_, _) => _sounds.Play(UiSound.Tap), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>A preview from settings, which the button tick must not cut off.</summary>
    internal void Audition(Action play)
    {
        _lastCue = Environment.TickCount64;
        play();
    }

    internal void Cue(UiSound sound)
    {
        _lastCue = Environment.TickCount64;
        _sounds.Play(sound);
    }

    // ---- Dialog and page motion ----

    private void OpenOverlay()
    {
        _dialogGeneration++;
        var wasOpen = Overlay.IsVisible;
        Overlay.Opacity = 1;
        Overlay.IsVisible = true;
        if (wasOpen) return;
        Cue(UiSound.Open);
        Motion.Enter(DialogBox, "scale(0.94)");
    }

    private async void CloseOverlay()
    {
        if (!Overlay.IsVisible) return;
        var generation = ++_dialogGeneration;
        Cue(UiSound.Close);
        if (Motion.Enabled)
        {
            Overlay.Transitions = [new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }];
            Overlay.Opacity = 0;
            await Task.Delay(130);
        }
        if (generation != _dialogGeneration) return; // another dialog opened meanwhile
        Overlay.IsVisible = false;
        DialogContent.Children.Clear();
    }

    private void AnimatePage(bool files)
    {
        Motion.Enter(files ? FilesPage : DevicesPage);
        Motion.Enter(files ? FilesUnderline : DevicesUnderline, "scaleX(0.3)");
    }

    // ---- Drag and drop ----

    internal void ShowDropHint()
    {
        if (_dropHint is null)
        {
            var label = Ui.Text("Drop to add to un-cloud", size: 14);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            _dropHint = new Border
            {
                Margin = new Thickness(48, 52, 8, 8),
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(2),
                BorderBrush = Brush.Parse("#80FFFFFF"),
                Background = Brush.Parse("#14FFFFFF"),
                IsHitTestVisible = false,
                Child = label,
            };
            ((Grid)Content!).Children.Add(_dropHint);
            Motion.Enter(_dropHint, "scale(0.97)");
            _dropTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _dropTimer.Tick += (_, _) => HideDropHint();
        }
        _dropTimer!.Stop();
        _dropTimer.Start();
    }

    internal void HideDropHint()
    {
        _dropTimer?.Stop();
        if (_dropHint is not null) ((Grid)Content!).Children.Remove(_dropHint);
        _dropHint = null;
    }

    // ---- Transfers ----

    private void ShowTransfer(Transfer transfer)
    {
        if (!_cards.TryGetValue(transfer.Id, out var card))
        {
            if (_cards.Count == 0) Cue(UiSound.Launch);
            card = NewCard(transfer);
            _cards.Add(transfer.Id, card);
            _toasts.Children.Add(card.Root);
            // Keep the corner readable when many files arrive at once.
            while (_toasts.Children.Count > 4) _toasts.Children.RemoveAt(0);
            Motion.Enter(card.Root, "translateX(40px)");
        }

        if (transfer.State == TransferState.Running)
        {
            var percent = transfer.Total > 0 ? 100.0 * transfer.Done / transfer.Total.Value : 0;
            card.Bar.IsIndeterminate = transfer.Total is null;
            card.Bar.Value = percent;
            card.Status.Text = (transfer.FromPhone ? "Receiving " : "Adding ") + $"{percent:0}%";
            return;
        }

        var done = transfer.State == TransferState.Completed;
        var color = done ? "#61C554" : "#EC6A5E";
        card.Bar.IsIndeterminate = false;
        if (done) card.Bar.Value = 100;
        card.Status.Text = done ? (transfer.FromPhone ? "Received from phone" : "Added") : "Failed";
        card.Status.Foreground = Brush.Parse(color);
        card.Mark.Content = Ui.Icon(done ? Check : Cross, color: color);
        Motion.Enter(card.Mark, "scale(0.3)");
        if (!done) Motion.Shake(card.Root);
        Cue(!done ? UiSound.Error : transfer.FromPhone ? UiSound.Download : UiSound.Success);
        _ = Dismiss(transfer.Id, card, done ? 3000 : 6000);
    }

    private async Task Dismiss(Guid id, Card card, int after)
    {
        await Task.Delay(after);
        card.Root.Opacity = 0;
        await Task.Delay(200);
        _toasts.Children.Remove(card.Root);
        _cards.Remove(id);
    }

    private static Card NewCard(Transfer transfer)
    {
        var mark = new ContentControl { Width = 14, Height = 14 };
        var name = Ui.Text(transfer.Name);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(mark, 1);
        header.Children.Add(name);
        header.Children.Add(mark);
        var bar = new ProgressBar { Minimum = 0, Maximum = 100, MinWidth = 0, Height = 4, Foreground = Brushes.White };
        var status = Ui.Text("", muted: true, size: 11);
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.AddRange([header, bar, status]);
        var root = new Border
        {
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(10),
            Background = Brush.Parse("#0E0E0E"),
            BorderBrush = Brush.Parse("#1AFFFFFF"),
            BorderThickness = new Thickness(1),
            Child = panel,
        };
        return new Card(root, mark, status, bar);
    }

}

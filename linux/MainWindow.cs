using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Beam.Linux;

internal sealed class MainWindow : Window
{
    private static readonly IBrush BackgroundBrush = Brush.Parse("#080D19");
    private static readonly IBrush PanelBrush = Brush.Parse("#101A2B");
    private static readonly IBrush BorderBrush = Brush.Parse("#24344D");
    private static readonly IBrush AccentBrush = Brush.Parse("#52D6FF");
    private static readonly IBrush MutedBrush = Brush.Parse("#93A4BE");

    private readonly MpvPlayer player;
    private readonly LinuxReceiver receiver;
    private readonly TextBlock status;
    private readonly TextBlock deviceName;
    private readonly TextBlock portLabel;
    private readonly Slider volumeSlider;
    private readonly Slider brightnessSlider;
    private readonly ComboBox aspectPicker;
    private readonly Button muteButton;
    private readonly ComboBox modePicker;
    private readonly Slider seekSlider;
    private readonly TextBlock timeLabel;
    private readonly TextBlock readyLabel;
    private readonly Border readyDot;
    private readonly TextBlock discoveryLabel;
    private readonly TextBlock sessionLabel;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool updatingSeek;
    private bool refreshing;
    private string? startError;
    private List<LanAddr> lan = new();
    private int tick;
    private bool mute;
    private readonly ScrollViewer homePage;
    private readonly ScrollViewer settingsPage;
    private readonly Button homeTab;
    private readonly Button settingsTab;

    public MainWindow()
    {
        Title = "Beam Cast";
        Width = 760;
        Height = 720;
        MinWidth = 560;
        MinHeight = 600;
        Background = BackgroundBrush;
        Foreground = Brush.Parse("#EDF5FF");

        player = new MpvPlayer();
        receiver = new LinuxReceiver(player);

        var renameButton = new Button
        {
            Content = "✎  Rename",
            Padding = new Thickness(14, 8),
            Background = PanelBrush,
            Foreground = AccentBrush
        };
        renameButton.Click += async (_, _) => await ShowRenameDialog();

        deviceName = new TextBlock { Text = receiver.Name, FontSize = 25, FontWeight = FontWeight.SemiBold };
        status = new TextBlock { Text = "Starting receiver…", FontSize = 14, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
        portLabel = new TextBlock { Text = "Preparing local network receiver", FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap };
        discoveryLabel = new TextBlock { Text = "Discovery: not discoverable yet.", FontSize = 13, TextWrapping = TextWrapping.Wrap };
        sessionLabel = new TextBlock { Text = "Session: no cast session.", FontSize = 13, TextWrapping = TextWrapping.Wrap };

        readyDot = new Border
        {
            Width = 9,
            Height = 9,
            CornerRadius = new CornerRadius(5),
            Background = MutedBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 9, 0)
        };
        readyLabel = new TextBlock { Text = "STARTING…", FontSize = 11, FontWeight = FontWeight.Bold, Foreground = MutedBrush };
        var readyRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        readyRow.Children.Add(readyDot);
        readyRow.Children.Add(readyLabel);

        var hero = new StackPanel { Spacing = 10 };
        hero.Children.Add(readyRow);
        hero.Children.Add(deviceName);
        hero.Children.Add(status);
        hero.Children.Add(portLabel);
        hero.Children.Add(discoveryLabel);
        hero.Children.Add(sessionLabel);

        var castCard = new Border
        {
            Background = PanelBrush,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(24),
            Child = hero
        };

        var stepsTitle = new TextBlock { Text = "How to cast", FontSize = 17, FontWeight = FontWeight.SemiBold };
        var stepsBody = new TextBlock
        {
            Text = "1. Connect the sending device to the same Wi-Fi or network as this computer.\n2. Open a DLNA/UPnP-capable app (VLC, BubbleUPnP, Kodi, a gallery or music app with a cast button).\n3. Tap its cast / renderer button and choose the device named above.\n\nBeam Cast is a DLNA/UPnP receiver. Google Cast (the Chrome cast button) is not supported.",
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 22,
            Foreground = MutedBrush
        };
        var stepsCard = new Border
        {
            Background = PanelBrush,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(22),
            Child = new StackPanel { Spacing = 10, Children = { stepsTitle, stepsBody } }
        };

        var controlsTitle = new TextBlock { Text = "Player controls", FontSize = 17, FontWeight = FontWeight.SemiBold };
        var controlsNote = new TextBlock { Text = "These control the mpv video window while media is playing. mpv's own on-screen controls provide seek, play/pause and full screen inside the video window.", FontSize = 12, Foreground = MutedBrush };
        modePicker = new ComboBox
        {
            ItemsSource = new[] { "Fit", "Fill", "Original", "Stretch" },
            SelectedIndex = 0,
            MinWidth = 125,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        modePicker.SelectionChanged += (_, _) =>
        {
            if (modePicker.SelectedItem is string pictureMode) SafePlayer(() => player.SetPictureMode(pictureMode));
        };
        aspectPicker = new ComboBox
        {
            ItemsSource = new[] { "Auto", "4:3", "16:9", "21:9" },
            SelectedIndex = 0,
            MinWidth = 125,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        aspectPicker.SelectionChanged += (_, _) =>
        {
            if (aspectPicker.SelectedItem is string ratio) SafePlayer(() => player.SetAspectRatio(ratio));
        };

        volumeSlider = new Slider { Minimum = 0, Maximum = 100, Value = 80, MinWidth = 140, VerticalAlignment = VerticalAlignment.Center };
        volumeSlider.ValueChanged += (_, e) => SafePlayer(() => player.SetVolume((int)e.NewValue));
        muteButton = new Button { Content = "♫", Width = 44, Height = 38, Background = BackgroundBrush, Foreground = AccentBrush };
        muteButton.Click += (_, _) =>
        {
            mute = !mute;
            SafePlayer(() => player.SetMute(mute));
            muteButton.Content = mute ? "×" : "♫";
        };

        brightnessSlider = new Slider { Minimum = -100, Maximum = 100, Value = 0, MinWidth = 140, VerticalAlignment = VerticalAlignment.Center };
        brightnessSlider.ValueChanged += (_, e) => SafePlayer(() => player.SetBrightness((int)e.NewValue));

        var playButton = new Button { Content = "Play / pause", Padding = new Thickness(12, 8), Background = BackgroundBrush, Foreground = AccentBrush };
        playButton.Click += (_, _) => SafePlayer(player.TogglePause);
        var fullscreenButton = new CheckBox { Content = "Full screen" };
        fullscreenButton.IsCheckedChanged += (_, _) => SafePlayer(() => player.SetFullscreen(fullscreenButton.IsChecked == true));
        seekSlider = new Slider { Minimum = 0, Maximum = 1, Value = 0, MinWidth = 140, IsEnabled = false, VerticalAlignment = VerticalAlignment.Center };
        seekSlider.ValueChanged += (_, e) =>
        {
            if (!updatingSeek) SafePlayer(() => player.Seek((long)(e.NewValue * 1000)));
        };
        timeLabel = new TextBlock { Text = "0:00 / 0:00", FontSize = 12, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Center };

        var transportRow = MakeControlRow("▶", "Playback", playButton, fullscreenButton);
        var seekRow = MakeControlRow("↔", "Seek", seekSlider, timeLabel);
        var modeRow = MakeControlRow("▣", "Picture mode", modePicker);
        var aspectRow = MakeControlRow("▭", "Force ratio", aspectPicker);
        var volumeRow = MakeControlRow("♫", "Sound", volumeSlider, muteButton);
        var brightnessRow = MakeControlRow("☼", "Video filter", brightnessSlider);

        var controlsPanel = new StackPanel { Spacing = 14 };
        controlsPanel.Children.Add(controlsTitle);
        controlsPanel.Children.Add(controlsNote);
        controlsPanel.Children.Add(transportRow);
        controlsPanel.Children.Add(seekRow);
        controlsPanel.Children.Add(modeRow);
        controlsPanel.Children.Add(aspectRow);
        controlsPanel.Children.Add(volumeRow);
        controlsPanel.Children.Add(brightnessRow);
        controlsPanel.Children.Add(new TextBlock
        {
            Text = "Video filter changes only the picture mpv draws. It does not change your screen's backlight brightness.",
            FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap
        });

        var controlsCard = new Border
        {
            Background = PanelBrush,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(22),
            Child = controlsPanel
        };

        var footer = new TextBlock
        {
            Text = "Beam Cast  ·  local network only  ·  DLNA / UPnP (no Google Cast)  ·  powered by mpv",
            FontSize = 11,
            Foreground = MutedBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0)
        };

        var renameTitle = new TextBlock { Text = "Name on the network", FontSize = 17, FontWeight = FontWeight.SemiBold };
        var renameNote = new TextBlock { Text = "This is the name other devices see in their cast list.", FontSize = 12, Foreground = MutedBrush };
        var renameCard = new Border
        {
            Background = PanelBrush,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(18),
            Padding = new Thickness(22),
            Child = new StackPanel { Spacing = 12, Children = { renameTitle, renameNote, renameButton } }
        };

        var homePanel = new StackPanel { Spacing = 16 };
        homePanel.Children.Add(castCard);
        homePanel.Children.Add(stepsCard);
        homePanel.Children.Add(footer);
        homePage = new ScrollViewer { Content = new Border { Padding = new Thickness(24), Child = homePanel } };

        var settingsPanel = new StackPanel { Spacing = 16 };
        settingsPanel.Children.Add(renameCard);
        settingsPanel.Children.Add(controlsCard);
        settingsPage = new ScrollViewer { IsVisible = false, Content = new Border { Padding = new Thickness(24), Child = settingsPanel } };

        homeTab = MakeTab("Home", () => ShowPage(false));
        settingsTab = MakeTab("Settings", () => ShowPage(true));
        var tabs = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Background = PanelBrush };
        Grid.SetColumn(settingsTab, 1);
        tabs.Children.Add(homeTab);
        tabs.Children.Add(settingsTab);
        Grid.SetRow(tabs, 1);

        var pages = new Grid();
        pages.Children.Add(homePage);
        pages.Children.Add(settingsPage);
        var root = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        root.Children.Add(pages);
        root.Children.Add(tabs);
        Content = root;
        ShowPage(false);

        timer.Tick += (_, _) => RefreshStatus();
        Opened += (_, _) => { StartReceiverAutomatically(); RefreshStatus(); timer.Start(); };
        Closed += (_, _) => { timer.Stop(); receiver.Dispose(); };
    }

    private Button MakeTab(string label, Action onClick)
    {
        var b = new Button
        {
            Content = label,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Padding = new Thickness(0, 14),
            FontSize = 15,
            FontWeight = FontWeight.SemiBold,
            Background = PanelBrush,
            CornerRadius = new CornerRadius(0)
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    private void ShowPage(bool settings)
    {
        settingsPage.IsVisible = settings;
        homePage.IsVisible = !settings;
        homeTab.Foreground = settings ? MutedBrush : AccentBrush;
        settingsTab.Foreground = settings ? AccentBrush : MutedBrush;
    }

    private static StackPanel MakeControlRow(string glyph, string label, Control control, Control? trailing = null)
    {
        var title = new TextBlock
        {
            Text = glyph + "  " + label,
            Width = 125,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brush.Parse("#C8D5E8")
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("125,*,Auto"), ColumnSpacing = 12 };
        row.Children.Add(title);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        if (trailing != null)
        {
            Grid.SetColumn(trailing, 2);
            row.Children.Add(trailing);
        }
        return new StackPanel { Children = { row } };
    }

    private void StartReceiverAutomatically()
    {
        try
        {
            receiver.Start();
        }
        catch (Exception ex)
        {
            startError = ex.Message;
        }
    }

    private void SafePlayer(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or InvalidOperationException)
        {
            status.Text = "Player command failed: " + ex.Message;
        }
    }

    /// <summary>Redraws the Ready to Cast card from the real receiver state (once per second).</summary>
    private void RefreshStatus()
    {
        if (tick++ % 5 == 0) lan = Lan.Addresses();
        var device = receiver.Device;
        var ssdp = receiver.Ssdp;
        string? error = startError;
        bool listening = receiver.IsRunning && ssdp is { Running: true };
        if (error == null && receiver.IsRunning && ssdp is { Running: false })
            error = "Network discovery stopped. Restart Beam Cast if this stays.";
        var st = ReadyState.Compute(listening && error == null, error, lan.Count,
            device?.State, device?.SubscriberCount ?? 0, ssdp?.SearchesAnswered ?? 0, ssdp?.LastSearchAgoSeconds ?? -1);

        IBrush brush = st.Level switch
        {
            ReadyLevel.Ready => AccentBrush,
            ReadyLevel.Error => Brush.Parse("#FF8A80"),
            ReadyLevel.NoNetwork => Brush.Parse("#FBBF24"),
            _ => MutedBrush
        };
        readyDot.Background = brush;
        readyLabel.Foreground = brush;
        readyLabel.Text = st.Headline.ToUpperInvariant();
        status.Text = st.Level == ReadyLevel.Ready ? "Visible as the device above to DLNA/UPnP cast apps" : st.Detail;
        portLabel.Text = receiver.IsRunning && lan.Count > 0
            ? $"This computer: {lan[0].Ip} · HTTP port {receiver.Port}"
            : lan.Count == 0 ? "No Wi-Fi or Ethernet connection found" : "";
        discoveryLabel.Text = "Discovery: " + st.Discovery;
        sessionLabel.Text = "Session: " + st.Session;

        if (!receiver.IsRunning || refreshing) return;
        refreshing = true;
        Task.Run(() =>
        {
            try { player.Refresh(); }
            finally
            {
                Dispatcher.UIThread.Post(() =>
                {
                    refreshing = false;
                    ShowPosition();
                });
            }
        });
    }

    private void ShowPosition()
    {
        long pos = player.PositionMs, dur = player.DurationMs;
        updatingSeek = true;
        seekSlider.IsEnabled = dur > 0;
        seekSlider.Maximum = Math.Max(1, dur / 1000.0);
        seekSlider.Value = Math.Min(seekSlider.Maximum, pos / 1000.0);
        updatingSeek = false;
        timeLabel.Text = Clock(pos) + " / " + Clock(dur);
    }

    private static string Clock(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    private async Task ShowRenameDialog()
    {
        var input = new TextBox { Text = receiver.Name, MinWidth = 260 };
        var save = new Button { Content = "Save name", HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(14, 8) };
        var dialog = new Window
        {
            Title = "Rename Beam Cast device",
            Width = 360,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            Background = BackgroundBrush,
            Foreground = Brush.Parse("#EDF5FF"),
            Content = new Border
            {
                Padding = new Thickness(22),
                Child = new StackPanel
                {
                    Spacing = 14,
                    Children =
                    {
                        new TextBlock { Text = "Device name", FontWeight = FontWeight.SemiBold },
                        input,
                        save
                    }
                }
            }
        };

        save.Click += (_, _) =>
        {
            var newName = input.Text?.Trim();
            if (string.IsNullOrWhiteSpace(newName)) return;
            receiver.Rename(newName);
            deviceName.Text = receiver.Name;
            dialog.Close();
        };
        await dialog.ShowDialog(this);
    }
}

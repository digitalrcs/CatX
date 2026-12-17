using System.ComponentModel;
using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CatX.Models;
using CatX.Services;
using Forms = System.Windows.Forms;

namespace CatX;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly KeyboardGuard _keyboardGuard = new();
    private readonly DispatcherTimer _autoLockTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _heroTimer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly System.Diagnostics.Stopwatch _heroClock = new();
    private AppSettings _settings;
    private readonly List<CatOverlayWindow> _overlays = [];
    private Forms.NotifyIcon? _trayIcon;
    private Forms.ToolStripMenuItem? _trayDisableItem;
    private long? _autoLockMonitoringStartedAt;
    private bool _trayTipShown;
    private bool _loading = true;
    private bool _reviewing;
    private bool _syncingPicker;
    private readonly bool _reviewOnly = Environment.GetCommandLineArgs().Contains("--review");

    public MainWindow()
    {
        InitializeComponent();
        UpdateStatus.Text = $"CatX {CatUpdate.Current.ToString(3)}";
        StartupCheck.IsEnabled = !_reviewOnly && WindowsStartup.Current != null;
        if (StartupCheck.IsEnabled) RefreshStartup();
        _heroTimer.Tick += HeroTimer_Tick;
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { _heroClock.Start(); _heroTimer.Start(); }
            else { _heroTimer.Stop(); _heroClock.Stop(); }
        };
        Loaded += (_, _) =>
        {
            // Keep the taller default usable on small displays and at high DPI.
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var pixels = Forms.Screen.FromHandle(handle).WorkingArea;
            var transform = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var work = new Rect(transform.Transform(new System.Windows.Point(pixels.Left, pixels.Top)),
                transform.Transform(new System.Windows.Point(pixels.Right, pixels.Bottom)));
            MinHeight = Math.Min(MinHeight, work.Height);
            Height = Math.Min(Height, work.Height);
            Top = Math.Clamp(Top, work.Top, Math.Max(work.Top, work.Bottom - Height));
        };
        PreviewMouseDown += MainWindow_PreviewMouseDown;
        Deactivated += MainWindow_Deactivated;
        _settings = _reviewOnly ? new AppSettings { CatStyle = "Realistic Tabby", CatCount = 3,
            AdditionalCatStyles = ["Calico", "Midnight"] } : _settingsService.Load();
        LoadSettingsIntoControls();
        InitializeTrayIcon();
        _keyboardGuard.Unlocked += KeyboardGuard_Unlocked;
        _autoLockTimer.Tick += AutoLockTimer_Tick;
        _loading = false;
        UpdatePreferenceAvailability(false);
        ScheduleAutoLock(true);
        if (_reviewOnly)
        {
            Title = "CatX animation review - keyboard guard disabled";
            Loaded += (_, _) => StartReview();
        }
    }

    private void HeroTimer_Tick(object? sender, EventArgs e) => AnimateHero(_heroClock.Elapsed.TotalSeconds);

    internal void AnimateHero(double seconds)
    {
        // A quiet 24-second loop, anchored at the original illustration's feet.
        // Smooth pose changes; no desktop window, roaming, or guard interaction.
        static double Ease(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
        var t = seconds % 24;
        var sit = Ease((t - 5) / 1.5) * (1 - Ease((t - 12) / 1.5));
        var lie = Ease((t - 12) / 1.5) * (1 - Ease((t - 21) / 2));
        HeroRest.ScaleY = 1 - .2 * sit - .48 * lie;
        HeroFrontPaw.Angle = 65 * lie;
        HeroBackPaw.Angle = -35 * sit - 60 * lie;
        HeroTail.Angle = (4 + 3 * (1 - lie)) * Math.Sin(seconds * 1.6);
        var wink = Ease((t - 2.5) / .18) * (1 - Ease((t - 2.9) / .25));
        var blinkPhase = seconds % 5;
        var blink = Ease((blinkPhase - 4.4) / .12) * (1 - Ease((blinkPhase - 4.58) / .16));
        HeroLeftEye.ScaleY = 1 - .92 * Math.Max(lie, Math.Max(wink, blink));
        HeroRightEye.ScaleY = 1 - .92 * Math.Max(lie, blink);
    }

    private void LoadSettingsIntoControls()
    {
        CatPicker.ItemsSource = CatRoster.Styles;
        SelectByTag(UnlockCombo, _settings.UnlockChord.ToString());
        SelectByTag(AutoLockCombo, _settings.AutoLockAfterSeconds.ToString());
        ChaseCursorCheck.IsChecked = _settings.ChaseCursor;
        PlayfulMouseCheck.IsChecked = _settings.PlayfulMouse;
        SyncCatPicker();
    }

    private static void SelectByTag(System.Windows.Controls.ComboBox comboBox, string value) => comboBox.SelectedItem = comboBox.Items.OfType<ComboBoxItem>().FirstOrDefault(item => Equals(item.Tag, value)) ?? comboBox.Items[0];

    private void InitializeTrayIcon()
    {
        var openItem = new Forms.ToolStripMenuItem("Open CatX");
        _trayDisableItem = new Forms.ToolStripMenuItem("Disable keyboard guard") { Enabled = false };
        var exitItem = new Forms.ToolStripMenuItem("Exit CatX");
        var menu = new Forms.ContextMenuStrip();
        menu.Items.AddRange([openItem, _trayDisableItem, new Forms.ToolStripSeparator(), exitItem]);

        _trayIcon = new Forms.NotifyIcon
        {
            ContextMenuStrip = menu,
            Icon = LoadTrayIcon(),
            Text = "CatX Keyboard Guard",
            Visible = false
        };

        openItem.Click += (_, _) => Dispatcher.BeginInvoke(ShowFromTray);
        _trayDisableItem.Click += (_, _) => Dispatcher.BeginInvoke(DisableGuardFromTray);
        exitItem.Click += (_, _) => Dispatcher.BeginInvoke(Close);
        _trayIcon.DoubleClick += (_, _) => Dispatcher.BeginInvoke(ShowFromTray);
    }

    private static Icon LoadTrayIcon()
    {
        var resource = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/CatX;component/Assets/CatX.ico", UriKind.Absolute));
        if (resource is null)
            return (Icon)SystemIcons.Application.Clone();

        using var icon = new Icon(resource.Stream);
        return (Icon)icon.Clone();
    }

    private void PreferenceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || UnlockCombo.SelectedItem is not ComboBoxItem unlock || AutoLockCombo.SelectedItem is not ComboBoxItem autoLock) return;
        _settings.UnlockChord = Enum.Parse<UnlockChord>(unlock.Tag?.ToString() ?? nameof(UnlockChord.CtrlAltK));
        _settings.AutoLockAfterSeconds = int.Parse(autoLock.Tag?.ToString() ?? "0");
        SaveSettings();
        ApplyCatPreferences();
        UpdatePreferenceAvailability(_keyboardGuard.IsActive);
        ScheduleAutoLock(true);
    }

    private void GuardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_keyboardGuard.IsActive) DisableGuard("Guard disabled with the mouse."); else EnableGuard();
    }

    private void BehaviorPreferenceChanged(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        _settings.ChaseCursor = ChaseCursorCheck.IsChecked == true;
        _settings.PlayfulMouse = PlayfulMouseCheck.IsChecked == true;
        SaveSettings();
        ApplyCatPreferences();
    }

    private void StartReview()
    {
        if (_reviewing) return;
        if (_settings.CatStyle == "No cat" || _keyboardGuard.IsActive) return;
        try
        {
            ShowCats();
            _reviewing = true;
            // Preview must never unexpectedly lock the keyboard while the user is trying a cat.
            _autoLockTimer.Stop();
            _autoLockMonitoringStartedAt = null;
            StatusTitle.Text = "Cat preview";
            StatusDetail.Text = "Your keyboard is active. Wiggle the mouse to play.";
            UpdatePreferenceAvailability(false);
        }
        catch (Exception ex)
        {
            CloseCats();
            System.Windows.MessageBox.Show(this, ex.Message, "Cat preview unavailable", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void StopReview()
    {
        if (!_reviewing) return;
        CloseCats();
        _reviewing = false;
        UpdatePreferenceAvailability(false);
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
            MinimizeToTray();
    }

    private void MinimizeToTray()
    {
        if (_trayIcon is null) return;

        _trayIcon.Visible = true;
        ShowInTaskbar = false;
        Hide();

        if (_trayTipShown) return;
        _trayTipShown = true;
        _trayIcon.ShowBalloonTip(
            3000,
            "CatX is still running",
            "Right-click the cat icon to open CatX or disable the keyboard guard.",
            Forms.ToolTipIcon.Info);
    }

    internal void Start(bool inTray)
    {
        if (inTray)
        {
            _trayTipShown = true;
            MinimizeToTray();
        }
        else Show();
        if (!_reviewOnly && !Environment.GetCommandLineArgs().Contains("--no-update"))
            _ = CheckUpdatesAsync(false);
    }

    private void RefreshStartup()
    {
        try { StartupCheck.IsChecked = WindowsStartup.Current!.Enabled; }
        catch (Exception ex) when (WindowsStartup.IsAccessError(ex))
        {
            StartupCheck.IsEnabled = false;
            StartupCheck.ToolTip = "Windows startup settings are unavailable.";
        }
    }

    private void Startup_Click(object sender, RoutedEventArgs e)
    {
        if (_reviewOnly || WindowsStartup.Current is not { } startup) return;
        try { startup.Enabled = StartupCheck.IsChecked == true; }
        catch (Exception ex) when (WindowsStartup.IsAccessError(ex))
        {
            StartupCheck.IsChecked = StartupCheck.IsChecked != true;
            RefreshStartup();
            System.Windows.MessageBox.Show(this, "Windows could not change the sign-in setting. " + ex.Message,
                "CatX startup", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    internal void ShowFromTray()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = WindowState.Normal;
        Activate();
        if (_trayIcon is not null) _trayIcon.Visible = false;
    }

    private void DisableGuardFromTray()
    {
        if (!_keyboardGuard.IsActive) return;
        DisableGuard("Guard disabled from the system tray.");
        _trayIcon?.ShowBalloonTip(
            2500,
            "Keyboard guard disabled",
            "Your keyboard is active again.",
            Forms.ToolTipIcon.Info);
    }

    private void EnableGuard()
    {
        if (_downloading) _updateToken?.Cancel();
        if (_reviewOnly) return;
        StopReview();
        try
        {
            _autoLockTimer.Stop();
            _autoLockMonitoringStartedAt = null;
            if (_settings.CatStyle != "No cat")
            {
                ShowCats();
            }
            // Decode every selected coat before installing the keyboard hook.
            // Loading several realistic cats must never delay recovery input.
            _keyboardGuard.Enable(_settings.UnlockChord);
            SetLockedVisualState(true, $"Hold {_settings.UnlockChord.ToDisplayName()} to restore typing.");
        }
        catch (Exception ex)
        {
            _keyboardGuard.Disable(); CloseCats();
            System.Windows.MessageBox.Show(this, ex.Message, "CatX could not start", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void KeyboardGuard_Unlocked(object? sender, EventArgs e) => Dispatcher.Invoke(() => DisableGuard($"Unlocked with {_settings.UnlockChord.ToDisplayName()}."));

    private void DisableGuard(string detail)
    {
        _keyboardGuard.Disable(); CloseCats();
        SetLockedVisualState(false, detail); Activate(); ScheduleAutoLock();
    }

    private void SetLockedVisualState(bool locked, string detail)
    {
        GuardButton.Content = locked ? "Disable guard with mouse" : "Enable keyboard guard";
        GuardButton.Background = Brush(locked ? "#3E8878" : "#F46F55");
        StatusCard.Background = Brush(locked ? "#DDF1E9" : "#FFF0CC");
        StatusDot.Fill = Brush(locked ? "#3E8878" : "#D89B24");
        StatusTitle.Text = locked ? "Keyboard guard is active" : "Guard is ready";
        StatusDetail.Text = detail;
        if (_trayDisableItem is not null) _trayDisableItem.Enabled = locked;
        UpdatePreferenceAvailability(locked);
    }

    private void UpdatePreferenceAvailability(bool locked)
    {
        UpdateButton.IsEnabled = !locked && !_reviewOnly && !_reviewing;
        CatPickerButton.IsEnabled = CatPicker.IsEnabled = !locked && !_reviewing;
        if (!CatPickerButton.IsEnabled) CatPickerPopup.IsOpen = false;
        UnlockCombo.IsEnabled = AutoLockCombo.IsEnabled = !locked && !_reviewing;
        GuardButton.IsEnabled = !_reviewOnly;
        if (_reviewOnly) UnlockCombo.IsEnabled = AutoLockCombo.IsEnabled = false;
        ChaseCursorCheck.IsEnabled = PlayfulMouseCheck.IsEnabled = _settings.CatStyle != "No cat";
    }

    private void ScheduleAutoLock(bool updateIdleStatus = false)
    {
        _autoLockTimer.Stop();
        _autoLockMonitoringStartedAt = null;
        if (_keyboardGuard.IsActive || _reviewing || _reviewOnly) return;
        if (_settings.AutoLockAfterSeconds <= 0)
        {
            if (updateIdleStatus)
            {
                StatusTitle.Text = "Guard is ready";
                StatusDetail.Text = "Automatic locking is off. Your keyboard is active.";
            }
            return;
        }

        _autoLockMonitoringStartedAt = Environment.TickCount64;
        _autoLockTimer.Start();
        UpdateAutoLockStatus(TimeSpan.Zero);
    }

    private void AutoLockTimer_Tick(object? sender, EventArgs e)
    {
        if (_downloading) return;
        if (_autoLockMonitoringStartedAt is null || _keyboardGuard.IsActive)
        {
            _autoLockTimer.Stop();
            return;
        }

        if (!TryGetEffectiveIdleDuration(out var idleDuration))
        {
            _autoLockTimer.Stop();
            _autoLockMonitoringStartedAt = null;
            StatusTitle.Text = "Auto-lock unavailable";
            StatusDetail.Text = "Windows activity monitoring is unavailable. Enable the keyboard guard manually.";
            return;
        }

        if (idleDuration >= TimeSpan.FromSeconds(_settings.AutoLockAfterSeconds))
        {
            _autoLockTimer.Stop();
            _autoLockMonitoringStartedAt = null;
            EnableGuard();
            return;
        }

        UpdateAutoLockStatus(idleDuration);
    }

    private bool TryGetEffectiveIdleDuration(out TimeSpan idleDuration)
    {
        if (_autoLockMonitoringStartedAt is not long monitoringStartedAt ||
            !UserActivityMonitor.TryGetIdleDuration(out var desktopIdleDuration))
        {
            idleDuration = TimeSpan.Zero;
            return false;
        }

        var monitoringElapsed = Math.Max(0, Environment.TickCount64 - monitoringStartedAt);
        var effectiveIdle = UserActivityMonitor.EffectiveIdleMilliseconds(
            (long)desktopIdleDuration.TotalMilliseconds,
            monitoringElapsed);
        idleDuration = TimeSpan.FromMilliseconds(effectiveIdle);
        return true;
    }

    private void UpdateAutoLockStatus(TimeSpan idleDuration)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(_settings.AutoLockAfterSeconds - idleDuration.TotalSeconds));
        var remaining = seconds < 60 ? $"{seconds} second{(seconds == 1 ? "" : "s")}" : $"{Math.Ceiling(seconds / 60d):0} minute(s)";
        StatusTitle.Text = "Waiting for inactivity";
        StatusDetail.Text = $"The keyboard guard will enable after {remaining} with no keyboard or mouse activity.";
    }

    private static SolidColorBrush Brush(string color) => new((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color));

    protected override void OnClosing(CancelEventArgs e)
    {
        _autoLockTimer.Stop();
        _heroTimer.Stop();
        _heroTimer.Tick -= HeroTimer_Tick;
        _heroClock.Stop();
        _keyboardGuard.Dispose();
        CloseCats();
        if (_trayIcon is not null)
        {
            var trayImage = _trayIcon.Icon;
            _trayIcon.Visible = false;
            _trayIcon.ContextMenuStrip?.Dispose();
            _trayIcon.Dispose();
            trayImage?.Dispose();
        }
        _updateToken?.Cancel();
        base.OnClosing(e);
    }

    private void SyncCatPicker()
    {
        _syncingPicker = true;
        try
        {
            var roster = CatRoster.Resolve(_settings);
            var styles = roster.Select(cat => cat.CatStyle).Distinct().ToArray();
            // Preserve the keyboard focus and range-selection anchor on ordinary clicks.
            if (!styles.ToHashSet().SetEquals(CatPicker.SelectedItems.Cast<string>()))
            {
                CatPicker.SelectedItems.Clear();
                foreach (var style in styles) CatPicker.SelectedItems.Add(style);
            }
            CatSelectionSummary.Text = roster.Count == 0 ? "No cats" : string.Join(", ", roster.Select(cat => cat.CatStyle));
            CatSelectionHint.Text = "Ctrl-click names to select multiple cats.";
        }
        finally { _syncingPicker = false; }
    }

    private void CatPickerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _syncingPicker) return;
        var selected = CatPicker.SelectedItems.Cast<string>().ToArray();
        if (selected.Length > CatRoster.MaximumCats)
        {
            SyncCatPicker();
            CatSelectionHint.Text = "Choose up to 8 cats. Your previous selection is kept.";
            return;
        }
        CatRoster.SelectStyles(_settings, selected);
        _loading = true;
        try { LoadSettingsIntoControls(); }
        finally { _loading = false; }
        SaveSettings();
        UpdatePreferenceAvailability(_keyboardGuard.IsActive);
    }

    private void CatPickerButton_Click(object sender, RoutedEventArgs e)
    {
        // One owner for the dropdown state. Popup auto-dismissal used to close it
        // before the toggle processed the very same arrow click and reopened it.
        CatPickerPopup.IsOpen = !CatPickerPopup.IsOpen;
    }

    private void MainWindow_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!CatPickerPopup.IsOpen) return;
        if (e.OriginalSource is Visual source &&
            (source == CatPickerButton || CatPickerButton.IsAncestorOf(source) ||
             source == CatPickerPopup.Child || CatPickerPopup.Child.IsAncestorOf(source))) return;
        CatPickerPopup.IsOpen = false;
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e) => CatPickerPopup.IsOpen = false;

    private void CatPickerOpened(object? sender, EventArgs e) => CatPicker.Focus();

    private void ClearCats_Click(object sender, RoutedEventArgs e) => CatPicker.SelectedItems.Clear();

    private void CatPickerKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;
        CatPickerPopup.IsOpen = false;
        CatPickerButton.Focus();
        e.Handled = true;
    }

    private void ShowCats()
    {
        CloseCats();
        var roster = CatRoster.Resolve(_settings);
        var mouse = new ToyMouseBehavior();
        try
        {
            for (var i = 0; i < roster.Count; i++)
            {
                var overlay = new CatOverlayWindow(roster[i], i, roster.Count, mouse);
                _overlays.Add(overlay);
                overlay.Show();
            }
            foreach (var overlay in _overlays) overlay.SetCompanions(_overlays);
        }
        catch { CloseCats(); throw; }
    }

    private void CloseCats()
    {
        foreach (var overlay in _overlays) overlay.Close();
        _overlays.Clear();
    }

    private void ApplyCatPreferences()
    {
        var roster = CatRoster.Resolve(_settings);
        for (var i = 0; i < _overlays.Count && i < roster.Count; i++) _overlays[i].ApplyPreferences(roster[i]);
    }

    private void SaveSettings() { if (!_reviewOnly) _settingsService.Save(_settings); }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using HumanTyper.Core;
using HumanTyper.Services;
using InputMode = HumanTyper.Core.InputMode;

namespace HumanTyper;

public partial class MainWindow : Window
{
    private const string IdleHint = "Click where the text should go, then press Ctrl+Alt+T.";
    private const string TypingHint = "Typing. Ctrl+Alt+Up and Down change the speed.";

    private readonly AppSettings _s;
    private readonly DispatcherTimer _foregroundTimer;
    private readonly DispatcherTimer _progressTimer;
    private readonly DispatcherTimer _statsTimer;
    private readonly DispatcherTimer _saveTimer;

    private bool _loading = true;
    private HotkeyManager? _hotkeys;
    private IntPtr _hwnd;
    private IntPtr _lastTarget;
    private TypingSession? _session;
    private CancellationTokenSource? _countdown;
    private int? _escHotkey;
    private double _liveWpm;
    private bool _collapsed;
    private bool _settingsOpen;
    private double _expandedHeight;

    private const string SampleText = "This is how your typing will sound, with a pause here, and the odd mistake put right. ";
    private const int PreviewChars = 600;

    public MainWindow()
    {
        InitializeComponent();

        _s = SettingsService.Load();
        _liveWpm = _s.Wpm;

        _foregroundTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _foregroundTimer.Tick += (_, _) => TrackForeground();
        _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _progressTimer.Tick += (_, _) => UpdateSessionUi();
        _statsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _statsTimer.Tick += (_, _) => { _statsTimer.Stop(); UpdateStats(); };
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SettingsService.Save(_s); };

        ApplySettingsToUi();
        SourceInitialized += OnSourceInitialized;
        Closing += OnClosing;

        _loading = false;
        StatusText.Text = IdleHint;
        UpdateStats();
        UpdateButtons();
    }

    // ───────────────────────────── setup ─────────────────────────────

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        _hotkeys = new HotkeyManager(_hwnd);

        var failed = new List<string>();
        void Reg(string name, Key key, Action action, bool repeat = false)
        {
            if (_hotkeys.Register(ModifierKeys.Control | ModifierKeys.Alt, key, action, repeat) == null)
                failed.Add(name);
        }

        Reg("Ctrl+Alt+T", Key.T, StartFromHotkey);
        Reg("Ctrl+Alt+P", Key.P, TogglePause);
        Reg("Ctrl+Alt+S", Key.S, StopAll);
        Reg("Ctrl+Alt+Up", Key.Up, () => ChangeSpeed(+1), repeat: true);
        Reg("Ctrl+Alt+Down", Key.Down, () => ChangeSpeed(-1), repeat: true);

        if (failed.Count > 0)
            StatusText.Text = $"These hotkeys are taken by another app: {string.Join(", ", failed)}. Use the buttons instead.";

        _foregroundTimer.Start();
    }

    private void ApplySettingsToUi()
    {
        SpeedSlider.Maximum = Math.Max(AppSettings.SliderMaxWpm, Math.Ceiling(_s.Wpm / 50) * 50);
        SpeedSlider.Value = _s.Wpm;
        HumanizeSlider.Value = _s.Humanize * 100;
        VariationSlider.Value = _s.SpeedVariation * 100;
        TypoSlider.Value = _s.TypoRate * 100;
        StepSlider.Value = _s.SpeedStep;
        CountdownSlider.Value = _s.CountdownSeconds;
        OpacitySlider.Value = _s.Opacity * 100;
        ThinkingCheck.IsChecked = _s.ThinkingPauses;
        StripCheck.IsChecked = _s.StripIndentation;
        FocusCheck.IsChecked = _s.StopOnFocusChange;
        InputModeCombo.SelectedIndex = (int)_s.InputMode;
        NewlineCombo.SelectedIndex = (int)_s.NewlineMode;

        Opacity = _s.Opacity;
        Width = _s.Width;
        Height = _s.Height;
        if (_s.Left is double left && _s.Top is double top && IsOnScreen(left, top))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = SystemParameters.WorkArea.Right - Width - 24;
            Top = SystemParameters.WorkArea.Bottom - Height - 24;
        }

        UpdateSpeedText();
        UpdateSettingLabels();
    }

    private static bool IsOnScreen(double left, double top) =>
        left >= SystemParameters.VirtualScreenLeft - 50 &&
        top >= SystemParameters.VirtualScreenTop - 10 &&
        left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80 &&
        top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 40;

    // ───────────────────────────── target tracking ─────────────────────────────

    private void TrackForeground()
    {
        if (_session != null) return; // the session shows its own target

        var fg = NativeMethods.GetForegroundWindow();
        if (fg == IntPtr.Zero || fg == _hwnd) return;
        string title = NativeMethods.GetWindowTitle(fg);
        if (string.IsNullOrWhiteSpace(title)) return; // taskbar, desktop, popups

        _lastTarget = fg;
        TargetText.Text = "to " + title;
        TargetText.ToolTip = title;
    }

    // ───────────────────────────── start / pause / stop ─────────────────────────────

    private void StartFromHotkey()
    {
        if (_session != null || _countdown != null) return;
        var fg = NativeMethods.GetForegroundWindow();
        var target = fg != IntPtr.Zero && fg != _hwnd ? fg : _lastTarget;
        _ = StartTypingAsync(target);
    }

    private async Task StartTypingAsync(IntPtr target)
    {
        if (_session != null || _countdown != null) return;

        string text = InputBox.Text;
        if (string.IsNullOrEmpty(text))
        {
            StatusText.Text = "Paste some text into the box first.";
            return;
        }
        if (target == IntPtr.Zero || !NativeMethods.IsWindow(target))
        {
            StatusText.Text = "Click into the window you want to type in first, then press Start or Ctrl+Alt+T.";
            return;
        }

        var plan = TypingPlanner.Build(text, _s.ToTypingOptions());
        if (plan.Count == 0)
        {
            StatusText.Text = "Nothing to type.";
            return;
        }

        if (_settingsOpen) ShowSettings(false);
        InputBox.IsReadOnly = true;
        SetNoActivate(true); // clicking our buttons now won't steal focus from the target
        NativeMethods.SetForegroundWindow(target);

        _countdown = new CancellationTokenSource();
        _escHotkey = _hotkeys?.Register(ModifierKeys.None, Key.Escape, StopAll);
        UpdateButtons();

        try
        {
            for (int sec = _s.CountdownSeconds; sec > 0; sec--)
            {
                StatusText.Text = $"Starting in {sec}. Click exactly where the text should go.";
                await Task.Delay(1000, _countdown.Token);
            }
        }
        catch (TaskCanceledException)
        {
            _countdown = null;
            FinishUi("Cancelled.");
            return;
        }
        _countdown = null;

        // The user may have clicked into a different window during the countdown.
        var fg = NativeMethods.GetForegroundWindow();
        if (fg == _hwnd) NativeMethods.SetForegroundWindow(target);
        else if (fg != IntPtr.Zero) target = fg;

        var sender = new KeySender { Mode = _s.InputMode, Newline = _s.NewlineMode };
        var session = new TypingSession(plan, sender, () => Volatile.Read(ref _liveWpm))
        {
            TargetWindow = target,
            StopOnFocusChange = _s.StopOnFocusChange,
        };
        session.FocusLost += () => Dispatcher.BeginInvoke(new Action(OnFocusLost));
        _session = session;

        StatusText.Text = TypingHint;
        UpdateButtons();
        UpdateSessionUi();
        _progressTimer.Start();

        var result = await session.RunAsync();

        _progressTimer.Stop();
        UpdateSessionUi();
        _session = null;

        string message = result switch
        {
            SessionResult.Completed => $"Typed {session.NetChars:N0} characters in {Format(session.ActiveTime)}, at {session.MeasuredWpm:0} words per minute.",
            SessionResult.Stopped => $"Stopped after {session.NetChars:N0} of {plan.NetChars:N0} characters.",
            _ => "Typing failed: " + session.Error + " If the target app runs as administrator, choose Restart as administrator in Settings.",
        };
        session.Dispose();
        FinishUi(message);
    }

    private void FinishUi(string message)
    {
        if (_escHotkey is int id)
        {
            _hotkeys?.Unregister(id);
            _escHotkey = null;
        }
        SetNoActivate(false);
        InputBox.IsReadOnly = false;
        StatusText.Text = message;
        UpdateButtons();
        UpdateStats();
    }

    private void StartButton_Click(object sender, RoutedEventArgs e) => _ = StartTypingAsync(_lastTarget);

    private void PauseButton_Click(object sender, RoutedEventArgs e) => TogglePause();

    private void StopButton_Click(object sender, RoutedEventArgs e) => StopAll();

    private void TogglePause()
    {
        var s = _session;
        if (s == null) return;

        if (s.IsPaused)
        {
            var fg = NativeMethods.GetForegroundWindow();
            if (fg == _hwnd || fg == IntPtr.Zero) NativeMethods.SetForegroundWindow(s.TargetWindow);
            else if (fg != s.TargetWindow) s.TargetWindow = fg; // continue where the user is now
            s.Resume();
            StatusText.Text = TypingHint;
        }
        else
        {
            s.Pause();
            StatusText.Text = "Paused. Press Ctrl+Alt+P to resume.";
        }
        UpdateButtons();
    }

    private void OnFocusLost()
    {
        if (_session == null) return;
        StatusText.Text = "Paused because you switched windows. Click back where the text stopped, then press Ctrl+Alt+P.";
        UpdateButtons();
    }

    private void StopAll()
    {
        _countdown?.Cancel();
        _session?.Stop();
    }

    // ───────────────────────────── live speed ─────────────────────────────

    private void ChangeSpeed(int direction) => SetSpeed(SpeedSlider.Value + direction * _s.SpeedStep);

    /// <summary>
    /// Sets any speed from 10 to 1500 WPM. The slider normally covers 10–250; a faster speed
    /// stretches it so the slider and the − / + buttons keep working at that range.
    /// </summary>
    private void SetSpeed(double wpm, bool fitSlider = false)
    {
        wpm = Math.Round(Math.Clamp(wpm, AppSettings.MinWpm, AppSettings.MaxWpm));
        double fitted = Math.Max(AppSettings.SliderMaxWpm, Math.Ceiling(wpm / 50) * 50);
        // Stretch the slider for fast speeds; a typed speed also shrinks it back to 10–250.
        if (wpm > SpeedSlider.Maximum || fitSlider) SpeedSlider.Maximum = fitted;
        SpeedSlider.Value = wpm;
        UpdateSpeedText();
    }

    private void SpeedBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyTypedSpeed();
            Keyboard.ClearFocus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            UpdateSpeedText(force: true);
            Keyboard.ClearFocus();
            e.Handled = true;
        }
        else if (e.Key == Key.Up || e.Key == Key.Down)
        {
            ChangeSpeed(e.Key == Key.Up ? +1 : -1);
            UpdateSpeedText(force: true);
            SpeedBox.SelectAll();
            e.Handled = true;
        }
    }

    private void SpeedBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        => Dispatcher.BeginInvoke(new Action(SpeedBox.SelectAll));

    private void SpeedBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => ApplyTypedSpeed();

    private void ApplyTypedSpeed()
    {
        string digits = SpeedBox.Text.Trim().Replace("wpm", "", StringComparison.OrdinalIgnoreCase).Trim();
        if (double.TryParse(digits, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out double wpm))
            SetSpeed(wpm, fitSlider: true);
        UpdateSpeedText(force: true);
    }

    private void SpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading) return;
        _s.Wpm = Math.Round(SpeedSlider.Value);
        Volatile.Write(ref _liveWpm, _s.Wpm); // the running session picks this up immediately
        UpdateSpeedText();
        QueueSave();
        if (_session == null) QueueStats();
        else UpdateSessionUi();
    }

    private void SlowerButton_Click(object sender, RoutedEventArgs e) => ChangeSpeed(-1);

    private void FasterButton_Click(object sender, RoutedEventArgs e) => ChangeSpeed(+1);

    private void UpdateSpeedText(bool force = false)
    {
        // Don't overwrite what the user is typing in the box.
        if (force || !SpeedBox.IsKeyboardFocusWithin) SpeedBox.Text = $"{SpeedSlider.Value:0}";
    }

    // ───────────────────────────── UI updates ─────────────────────────────

    private void UpdateButtons()
    {
        bool busy = _session != null || _countdown != null;
        bool paused = _session?.IsPaused == true;
        StartButton.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        RunKeys.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        PauseButton.IsEnabled = _session != null;
        StopButton.IsEnabled = busy;
        PauseLabel.Text = paused ? "Resume" : "Pause";
        SettingsButton.IsEnabled = !busy;
    }

    private void UpdateSessionUi()
    {
        var s = _session;
        if (s == null) return;
        Rhythm.Follow(s.Plan, s.Index, s.Progress, _s.Wpm);
        StatsText.Text = $"{s.NetChars:N0} of {s.Plan.NetChars:N0} characters, {Format(s.Remaining)} left";
        string title = NativeMethods.GetWindowTitle(s.TargetWindow);
        TargetText.Text = "to " + (string.IsNullOrEmpty(title) ? "the chosen window" : title);
    }

    private void QueueStats()
    {
        _statsTimer.Stop();
        _statsTimer.Start();
    }

    private void UpdateStats()
    {
        Placeholder.Visibility = !_settingsOpen && string.IsNullOrEmpty(InputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        if (_session != null) return;

        string text = TypingPlanner.Normalize(InputBox.Text, _s.StripIndentation);
        int chars = TypingPlanner.SplitUnits(text).Count;
        var estimate = TimeSpan.FromMinutes(chars / 5.0 / Math.Max(1, _s.Wpm));
        StatsText.Text = chars == 0
            ? "The strip above shows a sample of your typing rhythm."
            : $"{chars:N0} {(chars == 1 ? "character" : "characters")}, about {Format(estimate)} to type";
        PreviewRhythm(text);
    }

    /// <summary>Shows the start of a typical run with the current settings.</summary>
    private void PreviewRhythm(string text)
    {
        bool sample = string.IsNullOrWhiteSpace(text);
        string shown = sample ? string.Concat(SampleText, SampleText, SampleText, SampleText) : text.Length > PreviewChars ? text[..PreviewChars] : text;
        // A fixed seed keeps the pattern still, so moving a slider shows only what that slider does.
        Rhythm.Preview(TypingPlanner.Build(shown, _s.ToTypingOptions(), seed: 4), _s.Wpm, sample);
    }

    private static string Format(TimeSpan t)
    {
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes:00}m";
        if (t.TotalMinutes >= 1) return $"{(int)t.TotalMinutes}m {t.Seconds:00}s";
        return $"{Math.Max(0, (int)Math.Round(t.TotalSeconds))}s";
    }

    private void InputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading) return;
        Placeholder.Visibility = !_settingsOpen && string.IsNullOrEmpty(InputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        QueueStats();
    }

    // ───────────────────────────── settings ─────────────────────────────

    private void Setting_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ReadSettingsFromUi();

    private void Setting_Click(object sender, RoutedEventArgs e) => ReadSettingsFromUi();

    private void Setting_SelectionChanged(object sender, SelectionChangedEventArgs e) => ReadSettingsFromUi();

    private void ReadSettingsFromUi()
    {
        if (_loading) return;
        _s.Humanize = HumanizeSlider.Value / 100;
        _s.SpeedVariation = VariationSlider.Value / 100;
        _s.TypoRate = TypoSlider.Value / 100;
        _s.SpeedStep = StepSlider.Value;
        _s.CountdownSeconds = (int)CountdownSlider.Value;
        _s.Opacity = OpacitySlider.Value / 100;
        _s.ThinkingPauses = ThinkingCheck.IsChecked == true;
        _s.StripIndentation = StripCheck.IsChecked == true;
        _s.StopOnFocusChange = FocusCheck.IsChecked == true;
        _s.InputMode = (InputMode)Math.Max(0, InputModeCombo.SelectedIndex);
        _s.NewlineMode = (NewlineMode)Math.Max(0, NewlineCombo.SelectedIndex);
        Opacity = _s.Opacity;
        UpdateSettingLabels();
        QueueSave();
        QueueStats();
    }

    private void UpdateSettingLabels()
    {
        HumanizeText.Text = $"{HumanizeSlider.Value:0}%";
        VariationText.Text = $"±{VariationSlider.Value:0}%";
        TypoText.Text = $"{TypoSlider.Value:0.#}%";
        StepText.Text = $"{StepSlider.Value:0} wpm";
        CountdownText.Text = $"{CountdownSlider.Value:0} sec";
        OpacityText.Text = $"{OpacitySlider.Value:0}%";
    }

    private void QueueSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_collapsed) SetCollapsed(false);
        ShowSettings(!_settingsOpen);
    }

    private void ShowSettings(bool open)
    {
        _settingsOpen = open;
        SettingsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        PaperSheet.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        Placeholder.Visibility = !open && string.IsNullOrEmpty(InputBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        SettingsButton.Content = open ? "\uE72B" : "\uE713";
        SettingsButton.ToolTip = open ? "Back to text" : "Settings";
    }

    private void AdminButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SettingsService.Save(_s);
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (Win32Exception)
        {
            StatusText.Text = "Administrator restart was cancelled.";
        }
    }

    // ───────────────────────────── window chrome ─────────────────────────────

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) SetCollapsed(!_collapsed);
        else DragMove();
    }

    private void CollapseButton_Click(object sender, RoutedEventArgs e) => SetCollapsed(!_collapsed);

    /// <summary>Mini mode: only title, speed, controls and status stay visible.</summary>
    private void SetCollapsed(bool collapsed)
    {
        if (collapsed == _collapsed) return;
        _collapsed = collapsed;
        if (collapsed)
        {
            _expandedHeight = ActualHeight;
            BodyArea.Visibility = Visibility.Collapsed;
            StatsText.Visibility = Visibility.Collapsed;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            CollapseButton.Content = "\uE70D";
            CollapseButton.ToolTip = "Expand";
        }
        else
        {
            SizeToContent = SizeToContent.Manual;
            BodyArea.Visibility = Visibility.Visible;
            StatsText.Visibility = Visibility.Visible;
            Height = _expandedHeight > 0 ? _expandedHeight : _s.Height;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            CollapseButton.Content = "\uE70E";
            CollapseButton.ToolTip = "Mini mode";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void SetNoActivate(bool on)
    {
        if (_hwnd == IntPtr.Zero) return;
        int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
        ex = on ? ex | NativeMethods.WS_EX_NOACTIVATE : ex & ~NativeMethods.WS_EX_NOACTIVATE;
        NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, ex);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        StopAll();
        _s.Left = Left;
        _s.Top = Top;
        _s.Width = ActualWidth;
        _s.Height = _collapsed ? _expandedHeight : ActualHeight;
        SettingsService.Save(_s.Sanitize());
        _hotkeys?.Dispose();
    }
}

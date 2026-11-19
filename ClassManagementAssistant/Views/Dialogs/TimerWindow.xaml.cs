using System.Globalization;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class TimerWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(200) };

    private bool _isCountdown;
    private int _countdownTotal;   // 倒计时总秒数，0 表示未设定
    private double _elapsed;       // 已走过秒数
    private bool _running;

    public TimerWindow()
    {
        InitializeComponent();

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        _timer.Tick += OnTick;
        Closed += (_, _) => _timer.Stop();
    }

    // ---------------- 模式 ----------------

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (CountdownPanel is null) return;

        _isCountdown = DownRadio.IsChecked == true;

        _timer.Stop();
        _running = false;
        _elapsed = 0;
        StartButton.Content = "开始";

        CountdownPanel.Visibility = _isCountdown ? Visibility.Visible : Visibility.Collapsed;
        ModeHint.Text = _isCountdown ? "倒计时" : "正计时";

        if (_isCountdown) ApplyCountdownFromInputs();
        else
        {
            _countdownTotal = 0;
            UpdateDisplay();
        }
    }

    private void OnApplyCountdown(object sender, RoutedEventArgs e)
    {
        ApplyCountdownFromInputs();

        if (_countdownTotal <= 0)
        {
            MessageWindow.Show(this, "倒计时时长需要大于 0 秒。", "时长不正确");
            return;
        }

        _timer.Stop();
        _running = false;
        _elapsed = 0;
        StartButton.Content = "开始";
        UpdateDisplay();
    }

    private void ApplyCountdownFromInputs()
    {
        var minutes = ParseInt(MinuteBox.Text);
        var seconds = ParseInt(SecondBox.Text);

        if (minutes < 0) minutes = 0;
        if (seconds < 0) seconds = 0;
        if (seconds > 59) seconds = 59;

        _countdownTotal = minutes * 60 + seconds;
        UpdateDisplay();
    }

    private static int ParseInt(string text)
        => int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0;

    private void OnPreset(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out var seconds)) return;

        DownRadio.IsChecked = true;
        MinuteBox.Text = (seconds / 60).ToString();
        SecondBox.Text = "0";

        _countdownTotal = seconds;
        _elapsed = 0;
        _running = false;
        _timer.Stop();
        StartButton.Content = "开始";
        UpdateDisplay();
    }

    // ---------------- 计时 ----------------

    private void OnTick(object? sender, EventArgs e)
    {
        _elapsed += 0.2;

        if (_isCountdown)
        {
            if (_countdownTotal - _elapsed > 0)
            {
                UpdateDisplay();
                return;
            }

            _timer.Stop();
            _running = false;
            _elapsed = _countdownTotal;
            StartButton.Content = "开始";
            UpdateDisplay();
            SystemSounds.Exclamation.Play();
            Activate();
            return;
        }

        UpdateDisplay();
    }

    private void OnStartPause(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            _timer.Stop();
            _running = false;
            StartButton.Content = "继续";
            return;
        }

        if (_isCountdown)
        {
            // 未设定或已走完时，按输入框重新设定
            if (_countdownTotal <= 0 || _elapsed >= _countdownTotal)
            {
                ApplyCountdownFromInputs();
                _elapsed = 0;
            }

            if (_countdownTotal <= 0)
            {
                MessageWindow.Show(this, "请先设置倒计时时长，比如 5 分 0 秒。", "还没有时长");
                return;
            }
        }

        _timer.Start();
        _running = true;
        StartButton.Content = "暂停";
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        _timer.Stop();
        _running = false;
        _elapsed = 0;
        StartButton.Content = "开始";
        UpdateDisplay();
    }

    private void UpdateDisplay()
    {
        var seconds = _isCountdown
            ? Math.Max(0, _countdownTotal - _elapsed)
            : _elapsed;

        var span = TimeSpan.FromSeconds(Math.Floor(seconds));
        TimeText.Text = span.TotalHours >= 1
            ? $"{(int)span.TotalHours:00}:{span.Minutes:00}:{span.Seconds:00}"
            : $"{span.Minutes:00}:{span.Seconds:00}";

        if (_isCountdown && _countdownTotal > 0 && seconds <= 0)
            TimeText.Foreground = (System.Windows.Media.Brush)FindResource("Brush.Danger");
        else
            TimeText.Foreground = (System.Windows.Media.Brush)FindResource("Brush.Primary");
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}

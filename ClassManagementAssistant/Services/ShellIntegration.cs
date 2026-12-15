using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Views;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 托盘图标 + 桌面悬浮球 + 主窗口显隐的统一调度。
/// 主窗口关闭时不再退出程序，而是藏到后台，靠托盘或悬浮球唤回。
/// </summary>
public static class ShellIntegration
{
    private static MainWindow? _main;
    private static TrayIconService? _tray;
    private static FloatingBallWindow? _ball;
    private static bool _installed;

    /// <summary>跟着主窗口一起藏起来的其它窗口（加减分面板、各种对话框），唤回时按顺序放回来</summary>
    private static readonly List<Window> HiddenWithMain = new();

    /// <summary>主窗口是否还在"后台驻留"状态（被用户按了关闭按钮）</summary>
    public static bool IsHiddenToTray { get; private set; }

    /// <summary>主窗口当前是不是"看得见"（最小化也算看不见）</summary>
    public static bool IsMainVisible =>
        _main is { IsVisible: true } && _main.WindowState != WindowState.Minimized;

    // ---------------- 安装 ----------------

    /// <summary>主窗口首次加载后调用一次，创建托盘与悬浮球</summary>
    public static void Install(MainWindow main)
    {
        if (_installed) return;
        _installed = true;
        _main = main;

        // 第二个进程双击时，靠这个钩子把界面唤回来（而不是开出第二个窗口）
        SingleInstance.Listen(main);

        try
        {
            _tray = new TrayIconService();
            _tray.OpenRequested += ShowMain;
            _tray.BallToggleRequested += () => SetBallVisible(!AppConfig.Current.FloatingBallVisible);
            _tray.ExitRequested += App.ExitApp;
        }
        catch (Exception ex)
        {
            // 极少数精简系统没有通知区域，托盘创建失败也要保证主程序能用
            try
            {
                File.AppendAllText(Path.Combine(Db.DataFolder, "shell.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} 创建托盘图标失败：{ex}\r\n");
            }
            catch
            {
                // 日志写不进去就算了
            }
        }

        ApplyBall();
    }

    // ---------------- 主窗口 ----------------

    /// <summary>唤回主界面：还原最小化、显示、抢到前台</summary>
    public static void ShowMain()
    {
        var window = _main ?? Application.Current?.MainWindow as MainWindow;
        if (window is null) return;

        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;

        // 之前跟着主窗口一起藏起来的对话框，一并放回来
        foreach (var hidden in HiddenWithMain.ToList())
        {
            try
            {
                if (!hidden.IsVisible && hidden.IsLoaded) hidden.Show();
            }
            catch (InvalidOperationException)
            {
                // 窗口已经关了，忽略
            }
        }
        HiddenWithMain.Clear();

        window.Activate();
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero) SetForegroundWindow(handle);

        IsHiddenToTray = false;
        _ball?.SetDimmed(true);      // 主界面出来了，悬浮球压暗，别挡视线
    }

    /// <summary>
    /// 关闭按钮 / 点悬浮球 → 藏到后台（悬浮球和托盘还在）。
    /// 打开着的对话框（加减分面板等）也一起藏，否则主界面没了、对话框还杵在屏幕上。
    /// </summary>
    public static void HideMain()
    {
        var window = _main ?? Application.Current?.MainWindow as MainWindow;
        if (window is null) return;

        HiddenWithMain.Clear();
        foreach (var other in Application.Current?.Windows.OfType<Window>().ToList() ?? new List<Window>())
        {
            if (ReferenceEquals(other, window)) continue;
            if (other is FloatingBallWindow) continue;
            if (!other.IsVisible) continue;

            HiddenWithMain.Add(other);
            other.Hide();
        }

        window.Hide();
        IsHiddenToTray = true;
        _ball?.SetDimmed(false);
    }

    /// <summary>悬浮球单击：窗口开着就收起来，关着就打开</summary>
    public static void ToggleMain()
    {
        if (IsMainVisible) HideMain();
        else ShowMain();
    }

    // ---------------- 悬浮球 ----------------

    /// <summary>切换悬浮球显示，并写入配置</summary>
    public static void SetBallVisible(bool visible)
    {
        AppConfig.Save(c => c.FloatingBallVisible = visible);
        ApplyBall();
    }

    /// <summary>按配置同步悬浮球的显隐</summary>
    public static void ApplyBall()
    {
        var want = AppConfig.Current.FloatingBallVisible;

        if (want)
        {
            if (_ball is null)
            {
                var ball = new FloatingBallWindow();
                ball.Closed += (_, _) =>
                {
                    if (ReferenceEquals(_ball, ball)) _ball = null;
                };
                _ball = ball;
                ball.Show();
                ball.SetDimmed(_main is { IsVisible: true });
            }
            else if (!_ball.IsVisible)
            {
                _ball.Show();
            }
        }
        else if (_ball is not null)
        {
            var ball = _ball;
            _ball = null;
            ball.Close();
        }

        if (_tray is not null) _tray.BallVisible = want;
    }

    /// <summary>把悬浮球放回屏幕右侧</summary>
    public static void ResetBallPosition()
    {
        if (_ball is null) ApplyBall();
        _ball?.ResetPosition();
    }

    // ---------------- 退出 ----------------

    /// <summary>收掉托盘图标与悬浮球（退出前 / 进程退出时调用）</summary>
    public static void Teardown()
    {
        if (_ball is not null)
        {
            var ball = _ball;
            _ball = null;
            ball.Close();
        }

        if (_tray is not null)
        {
            var tray = _tray;
            _tray = null;
            tray.Dispose();
        }
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}

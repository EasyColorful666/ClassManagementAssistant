using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant.Views;

/// <summary>
/// 桌面悬浮球：置顶、无边框、可拖动，单击在「打开界面 / 收起界面」之间切换。
/// 主界面关掉后它仍然在桌面上，是用户找回程序的入口之一。
/// </summary>
public partial class FloatingBallWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const double EdgeMargin = 18;

    /// <summary>按下后移动超过这个距离（逻辑像素）才算拖动，小于就当单击</summary>
    private const double DragThreshold = 4;

    private bool _pressed;
    private bool _dragged;
    private POINT _lastCursor;
    private bool _dimmed;

    public FloatingBallWindow()
    {
        InitializeComponent();
        PlaceFromConfig();
    }

    // ---------------- 窗口样式 ----------------

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // 不放进 Alt+Tab 列表（只在桌面/托盘出现）
        var handle = new WindowInteropHelper(this).Handle;
        var style = GetWindowLong(handle, GwlExStyle);
        SetWindowLong(handle, GwlExStyle, style | WsExToolWindow);
    }

    // ---------------- 位置 ----------------

    /// <summary>按配置还原位置；没有记录或跑到屏幕外时贴回右侧居中</summary>
    private void PlaceFromConfig()
    {
        var config = AppConfig.Current;
        if (config.FloatBallLeft is { } left && config.FloatBallTop is { } top)
        {
            Left = left;
            Top = top;
        }
        else
        {
            MoveToDefault();
        }

        ClampToScreen();
    }

    private void MoveToDefault()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - EdgeMargin;
        Top = area.Top + (area.Height - Height) / 2;
    }

    /// <summary>把悬浮球送回默认位置（右侧垂直居中）</summary>
    public void ResetPosition()
    {
        MoveToDefault();
        ClampToScreen();
        SavePosition();
    }

    /// <summary>限制在虚拟桌面范围内，防止换显示器后悬浮球跑到看不见的地方</summary>
    private void ClampToScreen()
    {
        var left = SystemParameters.VirtualScreenLeft;
        var top = SystemParameters.VirtualScreenTop;
        var right = left + SystemParameters.VirtualScreenWidth;
        var bottom = top + SystemParameters.VirtualScreenHeight;

        Left = Math.Min(Math.Max(Left, left), right - Width);
        Top = Math.Min(Math.Max(Top, top), bottom - Height);
    }

    private void SavePosition()
    {
        var left = Math.Round(Left);
        var top = Math.Round(Top);
        AppConfig.Save(c =>
        {
            c.FloatBallLeft = left;
            c.FloatBallTop = top;
        });
    }

    // ---------------- 主界面可见时压暗一点，别太抢眼 ----------------

    public void SetDimmed(bool dimmed)
    {
        _dimmed = dimmed;
        AnimateOpacity(IsMouseOver ? 1.0 : dimmed ? 0.55 : 1.0);
    }

    private void AnimateOpacity(double target)
    {
        if (Math.Abs(Opacity - target) < 0.01) return;
        BeginAnimation(OpacityProperty,
            new DoubleAnimation(target, TimeSpan.FromMilliseconds(180)));
    }

    private void AnimateScale(double target)
    {
        var animation = new DoubleAnimation(target, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        BallScale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        BallScale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
    }

    private void OnBallMouseEnter(object sender, MouseEventArgs e) => AnimateScale(1.08);

    private void OnBallMouseLeave(object sender, MouseEventArgs e)
    {
        if (_pressed) return;   // 拖动时鼠标会跑出小窗口，别把球缩回去

        AnimateScale(1.0);
        AnimateOpacity(_dimmed ? 0.55 : 1.0);   // 鼠标移开时把悬停提亮收回去
    }

    // ---------------- 拖动 / 点击 ----------------

    /// <summary>
    /// 按下后移动超过阈值就算拖动，松开时不当成点击。
    /// 位移取 GetCursorPos 的物理像素再按窗口 DPI 换算成逻辑像素，
    /// 比 PointToScreen 稳定（高 DPI 下不会出现"球跟不上手"）。
    /// </summary>
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ButtonState != MouseButtonState.Pressed) return;
        if (!GetCursorPos(out _lastCursor)) return;

        _pressed = true;
        _dragged = false;
        CaptureMouse();
        AnimateOpacity(1.0);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_pressed || e.LeftButton != MouseButtonState.Pressed) return;
        if (!GetCursorPos(out var cursor)) return;

        var dx = cursor.X - _lastCursor.X;
        var dy = cursor.Y - _lastCursor.Y;

        if (!_dragged)
        {
            if (Math.Abs(dx) + Math.Abs(dy) < DragThreshold) return;
            _dragged = true;
            Cursor = Cursors.SizeAll;
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        Left += dx / dpi.DpiScaleX;
        Top += dy / dpi.DpiScaleY;
        _lastCursor = cursor;
        ClampToScreen();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_pressed) return;

        _pressed = false;
        ReleaseMouseCapture();
        Cursor = Cursors.Hand;

        if (_dragged)
        {
            // 拖动结束：记住位置，下次启动还在原处
            _dragged = false;
            SavePosition();
            AnimateOpacity(_dimmed ? 0.55 : 1.0);
            return;
        }

        // 没拖动 = 单击：窗口开着就收起来，关着就打开（不退出程序）
        ShellIntegration.ToggleMain();
    }

    // ---------------- 右键菜单 ----------------

    private void OnOpenMainClick(object sender, RoutedEventArgs e) => ShellIntegration.ShowMain();

    private void OnResetPositionClick(object sender, RoutedEventArgs e) => ResetPosition();

    private void OnHideClick(object sender, RoutedEventArgs e) => ShellIntegration.SetBallVisible(false);

    private void OnOpenFolderClick(object sender, RoutedEventArgs e)
        => Services.Dialogs.OpenFolder(Data.Db.DataFolder);

    private void OnExitClick(object sender, RoutedEventArgs e) => App.ExitApp();

    // ---------------- Win32 ----------------

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hWnd, int index, int value);
}

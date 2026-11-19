using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class ToastWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(2200) };

    public ToastWindow()
    {
        InitializeComponent();
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            FadeOut();
        };
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Position();
        // SizeToContent 下实际尺寸可能晚一步才算出来，尺寸变化后再校正一次
        SizeChanged += (_, _) => Position();
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        _timer.Start();
    }

    /// <summary>与 Border.Margin 一致，留给投影的透明边距</summary>
    private const double ShadowPad = 22;
    /// <summary>提示框视觉边缘距离所属窗口右下角的间距</summary>
    private const double EdgeGap = 26;

    private void Position()
    {
        if (Owner is { IsVisible: true } owner)
        {
            Left = owner.Left + owner.ActualWidth - ActualWidth - EdgeGap + ShadowPad;
            Top = owner.Top + owner.ActualHeight - ActualHeight - EdgeGap + ShadowPad;
        }
        else
        {
            // 没有主窗口时贴屏幕工作区右下角
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - EdgeGap + ShadowPad;
            Top = area.Bottom - ActualHeight - EdgeGap + ShadowPad;
        }
    }

    private void FadeOut()
    {
        var animation = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(260));
        animation.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, animation);
    }

    public static void ShowToast(Window? owner, string message, string title = "提示")
    {
        var window = new ToastWindow { Opacity = 0 };
        window.TitleText.Text = title;
        window.MessageText.Text = message;
        if (owner is { IsVisible: true }) window.Owner = owner;
        window.Show();
    }
}

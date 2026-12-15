using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 单实例守卫：双击多少次都只留一个进程。
/// <para>
/// 已经有一个在跑的时候，新进程只做一件事——通知老进程把主界面显示出来，然后自己退出。
/// 通知方式用「注册窗口消息 + 广播」：不占端口、不落临时文件，窗口被藏到后台时照样能收到。
/// </para>
/// </summary>
public static class SingleInstance
{
    /// <summary>互斥体名字。同名互斥体已存在 = 已经有实例在跑</summary>
    private const string MutexName = @"Local\ClassManagementAssistant.SingleInstance";

    private const int HwndBroadcast = 0xFFFF;

    /// <summary>唤醒消息。RegisterWindowMessage 保证同一个名字在各进程里拿到同一个 id</summary>
    private static readonly int ShowMessage =
        RegisterWindowMessage("ClassManagementAssistant.ShowMain");

    private static Mutex? _mutex;

    /// <summary>
    /// 抢占单实例名额。返回 false 表示"已经有一个在跑了"，调用方应该通知它然后退出。
    /// </summary>
    public static bool TryAcquire()
    {
        try
        {
            // 故意不释放：让互斥体跟着进程活，进程一退出系统自动放掉
            _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
            return createdNew;
        }
        catch (Exception)
        {
            // 拿不到互斥体（权限/系统异常）时不能把人挡在门外，按"只有一个"处理
            return true;
        }
    }

    /// <summary>让已经在跑的那个实例把主界面弹出来</summary>
    public static void NotifyExistingInstance()
        => PostMessage(new IntPtr(HwndBroadcast), ShowMessage, IntPtr.Zero, IntPtr.Zero);

    /// <summary>在窗口上挂监听：收到唤醒消息就显示主界面</summary>
    public static void Listen(Window window)
    {
        if (PresentationSource.FromVisual(window) is HwndSource source)
            source.AddHook(OnMessage);
    }

    private static IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != ShowMessage) return IntPtr.Zero;

        handled = true;

        // 走统一入口，顺带把悬浮球的明暗、隐藏状态一起收拾干净
        try
        {
            ShellIntegration.ShowMain();
        }
        catch (Exception)
        {
            // 还没装好外壳（极端时序）时退回最简单的方式
            if (Application.Current?.MainWindow is { } main)
            {
                main.Show();
                main.Activate();
            }
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegisterWindowMessage(string message);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}

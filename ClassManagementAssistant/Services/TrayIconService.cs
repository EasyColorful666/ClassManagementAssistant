using System.Drawing;
using System.Windows.Forms;
using ClassManagementAssistant.Data;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 系统托盘图标。WPF 没有托盘控件，这里用 WinForms 的 NotifyIcon，
/// 图标由 <see cref="AppIcon"/> 在运行时画出来。
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly ToolStripMenuItem _ballItem;
    private System.Drawing.Icon? _ownedIcon;

    /// <summary>点击托盘图标（左键）或菜单"打开"</summary>
    public event Action? OpenRequested;

    /// <summary>菜单里切换悬浮球显示</summary>
    public event Action? BallToggleRequested;

    /// <summary>菜单里退出程序</summary>
    public event Action? ExitRequested;

    public TrayIconService()
    {
        _ballItem = new ToolStripMenuItem("显示桌面悬浮球");
        _ballItem.Click += (_, _) => BallToggleRequested?.Invoke();

        var open = new ToolStripMenuItem("打开班级管理助手")
        {
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold)
        };
        open.Click += (_, _) => OpenRequested?.Invoke();

        var folder = new ToolStripMenuItem("打开数据目录");
        folder.Click += (_, _) => Dialogs.OpenFolder(Db.DataFolder);

        var exit = new ToolStripMenuItem("退出程序");
        exit.Click += (_, _) => ExitRequested?.Invoke();

        var menu = new ContextMenuStrip { ShowImageMargin = false, Font = new Font("Microsoft YaHei UI", 9f) };
        menu.Items.AddRange(new ToolStripItem[]
        {
            open,
            new ToolStripSeparator(),
            _ballItem,
            folder,
            new ToolStripSeparator(),
            exit
        });

        _ownedIcon = AppIcon.Create();
        _icon = new NotifyIcon
        {
            Icon = _ownedIcon,
            Text = "班级管理助手",
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenRequested?.Invoke();
        };
    }

    /// <summary>菜单项文字跟着悬浮球实际状态变，避免点了没反应的感觉</summary>
    public bool BallVisible
    {
        set => _ballItem.Text = value ? "隐藏桌面悬浮球" : "显示桌面悬浮球";
    }

    public void Dispose()
    {
        _icon.Visible = false;      // 先移除图标，否则退出后托盘里会留个"僵尸"
        _icon.Dispose();
        _ownedIcon?.Dispose();
        _ownedIcon = null;
    }
}

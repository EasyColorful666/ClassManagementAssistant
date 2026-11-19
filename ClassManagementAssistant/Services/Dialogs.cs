using System.Diagnostics;
using System.IO;
using System.Windows;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.ViewModels;
using ClassManagementAssistant.Views.Dialogs;
using Microsoft.Win32;

namespace ClassManagementAssistant.Services;

/// <summary>所有弹窗与导出入口的统一封装</summary>
public static class Dialogs
{
    private static Window? Owner => Application.Current?.MainWindow;

    public static bool Confirm(string message, string title = "请确认")
        => MessageWindow.Show(Owner, message, title, confirm: true);

    public static void Info(string message, string title = "提示")
        => MessageWindow.Show(Owner, message, title);

    public static void Toast(string message, string title = "完成")
        => ToastWindow.ShowToast(Owner, message, title);

    // ---------------- 学生 ----------------

    public static bool EditStudent(Student? student)
        => StudentEditorWindow.ShowEditor(Owner, student);

    public static void ScorePanel(IReadOnlyList<StudentCardViewModel> targets)
    {
        if (targets.Count == 0) return;
        var window = new ScorePanelWindow(new ScorePanelViewModel(targets));
        if (Owner is { IsVisible: true }) window.Owner = Owner;
        window.ShowDialog();
    }

    public static List<Student>? ImportStudents()
    {
        var window = new ImportStudentsWindow();
        if (Owner is { IsVisible: true }) window.Owner = Owner;
        return window.ShowDialog() == true ? window.Result : null;
    }

    public static StudentCardViewModel? PickStudent(List<StudentCardViewModel> students, string rewardName, int cost)
    {
        var window = new PickStudentWindow(students, rewardName, cost);
        if (Owner is { IsVisible: true }) window.Owner = Owner;
        return window.ShowDialog() == true ? window.Selected : null;
    }

    // ---------------- 奖品 / 规则 ----------------

    public static bool EditReward(Reward? reward) => RewardEditorWindow.ShowEditor(Owner, reward);

    public static bool EditRule(ScoreRule? rule, string category) => RuleEditorWindow.ShowEditor(Owner, rule, category);

    // ---------------- 小工具 ----------------

    /// <summary>是否需要在启动时显示首次使用向导</summary>
    public static bool ShouldShowWizard() => !AppConfig.Current.FirstRunDone;

    /// <summary>首次使用向导，返回是否完成（含跳过）</summary>
    public static bool ShowWizard()
    {
        var window = new SetupWizardWindow();
        return window.ShowDialog() == true;
    }

    public static bool EditClassName()
    {
        var window = new EditClassWindow();
        if (Owner is { IsVisible: true }) window.Owner = Owner;
        return window.ShowDialog() == true;
    }

    public static void RandomPick()
    {
        var students = StudentRepository.GetAll();
        if (students.Count == 0)
        {
            Info("还没有学生，先添加学生再来点名吧。", "随机点名");
            return;
        }

        var window = new RandomPickWindow(students);
        if (Owner is { IsVisible: true }) window.Owner = Owner;
        window.ShowDialog();
    }

    public static void OpenTimer()
    {
        var window = new TimerWindow();
        if (Owner is { IsVisible: true }) window.Owner = Owner;
        window.Show();
    }

    public static void ShowSeatMap()
    {
        var students = StudentRepository.GetAll();
        if (students.Count == 0)
        {
            Info("还没有学生，先添加学生再看座位表吧。", "座位表");
            return;
        }

        var window = new SeatMapWindow(students);
        if (Owner is { IsVisible: true }) window.Owner = Owner;
        window.ShowDialog();
    }

    // ---------------- 导出 ----------------

    public static void ExportExcel()
    {
        var className = AppConfig.Current.ClassName;
        var dialog = new SaveFileDialog
        {
            Title = "导出班级积分报表",
            FileName = ExportService.DefaultFileName(className),
            Filter = "Excel 工作簿 (*.xlsx)|*.xlsx",
            DefaultExt = ".xlsx",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            ExportService.Export(dialog.FileName, className);
            if (Confirm($"报表已导出：\n{dialog.FileName}\n\n现在打开看看吗？", "导出成功"))
            {
                Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
            }
        }
        catch (Exception ex)
        {
            Info($"导出失败：{ex.Message}", "导出失败");
        }
    }

    public static string? SaveBackupFile()
    {
        var dialog = new SaveFileDialog
        {
            Title = "备份数据库",
            FileName = $"班级数据备份_{DateTime.Now:yyyyMMdd_HHmm}.db",
            Filter = "SQLite 数据库 (*.db)|*.db",
            DefaultExt = ".db",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public static void OpenFolder(string path)
    {
        if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }
}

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

    /// <summary>导出数据文件（数据库 + 配置 + 报表打包成 zip）</summary>
    public static void ExportDataPackage()
    {
        var className = AppConfig.Current.ClassName;
        var dialog = new SaveFileDialog
        {
            Title = "导出数据文件",
            FileName = DataExportService.DefaultFileName(className),
            Filter = "数据备份包 (*.zip)|*.zip",
            DefaultExt = ".zip",
            AddExtension = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var result = DataExportService.Export(dialog.FileName, className);

            var message = $"已导出 {result.SizeKb} KB：\n{result.ZipPath}\n\n" +
                          $"包含 {result.StudentCount} 名学生、{result.RecordCount} 条积分记录，\n" +
                          $"以及配置文件和一份 Excel 报表。\n\n要打开所在文件夹吗？";

            if (Confirm(message, "导出成功")) RevealInExplorer(result.ZipPath);
        }
        catch (Exception ex)
        {
            Info($"导出失败：{ex.Message}", "导出失败");
        }
    }

    /// <summary>
    /// 导入数据文件：选一个导出过的 zip 备份包（或直接一个 classdata.db），
    /// 确认后替换当前数据，并把导入前的数据备份到 backups 目录，最后重启程序。
    /// </summary>
    public static void ImportDataPackage()
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入数据文件",
            Filter = "数据备份包 (*.zip)|*.zip|数据库文件 (*.db)|*.db|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
        };

        if (dialog.ShowDialog() != true) return;

        DataPackageInfo info;
        try
        {
            info = DataRestoreService.Inspect(dialog.FileName);
        }
        catch (Exception ex)
        {
            Info($"这个文件没法导入：\n{ex.Message}\n\n请选择本软件「导出数据文件」生成的 zip 包。", "导入失败");
            return;
        }

        var currentStudents = StudentRepository.Count();
        var message = $"要导入这个{info.KindText}吗？\n\n" +
                      $"班级：{info.ClassName}\n" +
                      $"数据：{info.StudentCount} 名学生、{info.RecordCount} 条积分记录\n" +
                      (info.ExportedAt is { } time ? $"文件时间：{time:yyyy-MM-dd HH:mm}\n" : string.Empty) +
                      $"\n导入后会用包里的数据替换当前的 {currentStudents} 名学生，这个操作不能撤销。\n" +
                      "现有数据会先自动备份到数据目录的 backups 文件夹。";

        if (!Confirm(message, "导入数据")) return;

        try
        {
            var result = DataRestoreService.Restore(dialog.FileName);

            Info($"导入完成：{result.StudentCount} 名学生、{result.RecordCount} 条积分记录。\n\n" +
                 $"导入前的数据已备份到：\n{result.BackupPath}\n\n" +
                 "程序会自动重启，重启后就能看到新数据。", "导入成功");

            RestartApp();
        }
        catch (Exception ex)
        {
            Info($"导入失败：{ex.Message}", "导入失败");
        }
    }

    /// <summary>重启程序（导入数据后要让 AppConfig / 数据库重新加载）</summary>
    public static void RestartApp()
    {
        var exe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
        {
            try
            {
                Process.Start(new ProcessStartInfo(exe)
                {
                    UseShellExecute = true,
                    WorkingDirectory = AppContext.BaseDirectory
                });
            }
            catch (Exception)
            {
                // 起不来就只退出，用户手动再打开也一样
            }
        }

        App.ExitApp();
    }

    /// <summary>在资源管理器里定位到某个文件</summary>
    public static void RevealInExplorer(string path)
    {
        if (!File.Exists(path)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    public static void OpenFolder(string path)
    {
        if (!Directory.Exists(path)) Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }
}

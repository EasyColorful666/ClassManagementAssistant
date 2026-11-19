using System.Collections.ObjectModel;
using System.Diagnostics;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassManagementAssistant.ViewModels;

/// <summary>设置页：班级信息 / 加减分规则 / 数据管理</summary>
public partial class SettingsViewModel : ObservableObject
{
    public event Action? SettingsSaved;

    public ObservableCollection<ScoreRule> PraiseRules { get; } = new();
    public ObservableCollection<ScoreRule> ImproveRules { get; } = new();

    [ObservableProperty]
    private string _className = string.Empty;

    [ObservableProperty]
    private string _teacherName = string.Empty;

    [ObservableProperty]
    private int _studentCount;

    [ObservableProperty]
    private int _recordCount;

    [ObservableProperty]
    private string _dataPath = Db.DbPath;

    /// <summary>配置文件（config.json）路径</summary>
    [ObservableProperty]
    private string _configPath = AppConfig.FilePath;

    /// <summary>版本号，取自程序集，避免界面上写死后忘记同步</summary>
    public string Version
    {
        get
        {
            var v = typeof(SettingsViewModel).Assembly.GetName().Version;
            return v is null ? "v1.0.0" : $"v{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    [ObservableProperty]
    private string _savedTip = string.Empty;

    public void Refresh()
    {
        ClassName = AppConfig.Current.ClassName;
        TeacherName = AppConfig.Current.TeacherName;
        StudentCount = StudentRepository.Count();
        RecordCount = ScoreRepository.CountRecords();

        PraiseRules.Clear();
        ImproveRules.Clear();
        foreach (var rule in ScoreRepository.GetRules(includeDisabled: true))
        {
            if (rule.Category == ScoreCategory.Praise) PraiseRules.Add(rule);
            else ImproveRules.Add(rule);
        }
    }

    [RelayCommand]
    private void Save()
    {
        AppConfig.Save(c =>
        {
            c.ClassName = string.IsNullOrWhiteSpace(ClassName) ? "我的班级" : ClassName.Trim();
            c.TeacherName = string.IsNullOrWhiteSpace(TeacherName) ? "班主任" : TeacherName.Trim();
        });
        ClassName = AppConfig.Current.ClassName;
        TeacherName = AppConfig.Current.TeacherName;
        SavedTip = $"已保存 · {DateTime.Now:HH:mm:ss}";
        SettingsSaved?.Invoke();
    }

    [RelayCommand]
    private void AddRule(string? category)
    {
        var cat = category == ScoreCategory.Improve ? ScoreCategory.Improve : ScoreCategory.Praise;
        if (Dialogs.EditRule(null, cat)) Refresh();
    }

    [RelayCommand]
    private void EditRule(ScoreRule? rule)
    {
        if (rule is null) return;
        if (Dialogs.EditRule(rule, rule.Category)) Refresh();
    }

    [RelayCommand]
    private void DeleteRule(ScoreRule? rule)
    {
        if (rule is null) return;
        if (!Dialogs.Confirm($"删除规则「{rule.Name}」？已产生过的积分记录不会受影响。", "删除规则")) return;
        ScoreRepository.DeleteRule(rule.Id);
        Refresh();
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        System.IO.Directory.CreateDirectory(Db.DataFolder);
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{Db.DataFolder}\"",
            UseShellExecute = true
        });
    }

    [RelayCommand]
    private void ExportExcel() => Dialogs.ExportExcel();

    [RelayCommand]
    private void Recalculate()
    {
        if (!Dialogs.Confirm("将按加减分流水重新计算所有学生的总分，用于数据对账。是否继续？", "重算积分")) return;
        StudentRepository.RecalculateTotals();
        Dialogs.Toast("所有学生积分已按流水重新计算完成。", "重算完成");
        Refresh();
    }

    [RelayCommand]
    private void BackupDatabase()
    {
        try
        {
            var target = Dialogs.SaveBackupFile();
            if (string.IsNullOrEmpty(target)) return;

            System.IO.File.Copy(Db.DbPath, target, overwrite: true);

            // 配置是单独的文件，一起备份，否则恢复时班级名称/老师姓名会丢
            var configTarget = string.Empty;
            if (System.IO.File.Exists(AppConfig.FilePath))
            {
                configTarget = System.IO.Path.ChangeExtension(target, ".config.json");
                System.IO.File.Copy(AppConfig.FilePath, configTarget, overwrite: true);
            }

            Dialogs.Toast(string.IsNullOrEmpty(configTarget)
                ? $"数据已备份到：\n{target}"
                : $"数据已备份到：\n{target}\n\n配置已备份到：\n{configTarget}", "备份成功");
        }
        catch (Exception ex)
        {
            Dialogs.Info($"备份失败：{ex.Message}", "备份失败");
        }
    }

    [RelayCommand]
    private void ClearAllData()
    {
        if (!Dialogs.Confirm("此操作会清空全部学生、积分记录、兑换记录，且不可恢复！\n建议先备份数据库。确定继续吗？",
                "清空全部数据"))
            return;

        if (!Dialogs.Confirm("再次确认：真的要清空所有数据吗？", "最后确认")) return;

        using (var conn = Db.Open())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "DELETE FROM ScoreRecord; DELETE FROM RedeemRecord; DELETE FROM Student;";
            cmd.ExecuteNonQuery();
        }

        Dialogs.Toast("数据已清空。", "已清空");
        Refresh();
        SettingsSaved?.Invoke();
    }
}

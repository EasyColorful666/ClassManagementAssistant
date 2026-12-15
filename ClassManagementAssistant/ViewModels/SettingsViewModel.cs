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

    /// <summary>点关闭按钮时藏到托盘（不退出）</summary>
    [ObservableProperty]
    private bool _closeToTray = true;

    /// <summary>桌面悬浮球是否显示</summary>
    [ObservableProperty]
    private bool _floatingBallVisible = true;

    // ---------------- 自动检查更新 ----------------

    /// <summary>更新接口地址（留空 = 直接查 GitHub 最新 Release）</summary>
    [ObservableProperty]
    private string _updateApiUrl = string.Empty;

    [ObservableProperty]
    private string _updateStatus = string.Empty;

    [ObservableProperty]
    private bool _hasUpdate;

    private string _updateDownloadUrl = string.Empty;

    /// <summary>Refresh 回填时不要去写配置文件</summary>
    private bool _syncing;

    partial void OnUpdateApiUrlChanged(string value)
    {
        if (_syncing) return;
        AppConfig.Save(c => c.UpdateApiUrl = (value ?? "").Trim());
    }

    partial void OnCloseToTrayChanged(bool value)
    {
        if (_syncing) return;
        AppConfig.Save(c => c.CloseToTray = value);
    }

    partial void OnFloatingBallVisibleChanged(bool value)
    {
        if (_syncing) return;
        ShellIntegration.SetBallVisible(value);
    }

    public void Refresh()
    {
        _syncing = true;
        try
        {
            ClassName = AppConfig.Current.ClassName;
            TeacherName = AppConfig.Current.TeacherName;
            CloseToTray = AppConfig.Current.CloseToTray;
            FloatingBallVisible = AppConfig.Current.FloatingBallVisible;
            UpdateApiUrl = AppConfig.Current.UpdateApiUrl;
        }
        finally
        {
            _syncing = false;
        }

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

    /// <summary>导出数据文件：数据库 + 配置 + 报表打包成一个 zip</summary>
    [RelayCommand]
    private void ExportDataFile() => Dialogs.ExportDataPackage();

    /// <summary>导入数据文件：从 zip 备份包 / classdata.db 恢复数据（会先备份当前数据）</summary>
    [RelayCommand]
    private void ImportDataFile() => Dialogs.ImportDataPackage();

    /// <summary>手动检查更新（设置页按钮）</summary>
    [RelayCommand]
    private async Task CheckUpdateAsync()
    {
        HasUpdate = false;
        _updateDownloadUrl = string.Empty;
        UpdateStatus = "正在检查更新…";
        try
        {
            var endpoint = string.IsNullOrWhiteSpace(UpdateApiUrl) ? null : UpdateApiUrl.Trim();
            var info = await UpdateService.FetchLatestAsync(endpoint);
            if (UpdateService.IsNewerThanCurrent(info.Version))
            {
                var url = UpdateService.PickDownloadUrl(info);
                _updateDownloadUrl = url;
                HasUpdate = !string.IsNullOrWhiteSpace(url);
                UpdateStatus = $"发现新版本 v{info.Version}（当前 v{UpdateService.CurrentVersionText}）";
            }
            else
            {
                UpdateStatus = $"已是最新版本 v{UpdateService.CurrentVersionText}";
            }
        }
        catch (Exception ex)
        {
            UpdateStatus = $"检查失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenUpdate()
    {
        if (!string.IsNullOrWhiteSpace(_updateDownloadUrl)) UpdateService.OpenDownload(_updateDownloadUrl);
    }

    /// <summary>把悬浮球放回屏幕右侧中线</summary>
    [RelayCommand]
    private void ResetBallPosition()
    {
        // 悬浮球被关掉了就先打开，否则"放回"没有任何可见反馈
        if (!AppConfig.Current.FloatingBallVisible) FloatingBallVisible = true;  // 属性变更会写配置并显示悬浮球
        ShellIntegration.ResetBallPosition();
        Dialogs.Toast("悬浮球已放回屏幕右侧。");
    }

    [RelayCommand]
    private void Recalculate()
    {
        if (!Dialogs.Confirm("将按加减分流水重新计算所有学生的总分，用于数据对账。是否继续？", "重算积分")) return;
        StudentRepository.RecalculateTotals();
        Dialogs.Toast("所有学生积分已按流水重新计算完成。", "重算完成");
        Refresh();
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

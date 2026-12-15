using ClassManagementAssistant.Data;
using ClassManagementAssistant.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassManagementAssistant.ViewModels;

public partial class MainViewModel : ObservableObject
{
    public StudentsViewModel Students { get; } = new();
    public HonorViewModel Honor { get; } = new();
    public RewardsViewModel Rewards { get; } = new();
    public RecordsViewModel Records { get; } = new();
    public SettingsViewModel Settings { get; } = new();
    public DictationViewModel Dictation { get; } = new();

    [ObservableProperty]
    private string _selectedNav = "students";

    [ObservableProperty]
    private object? _currentPage;

    [ObservableProperty]
    private string _className = "我的班级";

    [ObservableProperty]
    private string _teacherName = "班主任";

    [ObservableProperty]
    private string _pageTitle = "学生积分";

    [ObservableProperty]
    private string _pageSubtitle = string.Empty;

    [ObservableProperty]
    private string _classHeader = string.Empty;

    public MainViewModel()
    {
        Settings.SettingsSaved += () =>
        {
            LoadSettings();
            Students.Refresh();
        };
    }

    public void Initialize()
    {
        LoadSettings();
        SelectedNav = "students";
        ApplyNavigation("students");
    }

    private void LoadSettings()
    {
        ClassName = AppConfig.Current.ClassName;
        TeacherName = AppConfig.Current.TeacherName;
        UpdateHeader();
    }

    private void UpdateHeader()
    {
        ClassHeader = $"{ClassName}（{StudentRepository.Count()} 名学生）";
    }

    partial void OnSelectedNavChanged(string value)
    {
        // 离开听写页就别让语音在后台继续响
        if (value != "dictation") Dictation.Suspend();
        ApplyNavigation(value);
    }

    [RelayCommand]
    private void Navigate(string? nav) => SelectedNav = string.IsNullOrWhiteSpace(nav) ? "students" : nav;

    [RelayCommand]
    private void Export() => Dialogs.ExportExcel();

    /// <summary>多选：切到学生页并进入批量选择模式</summary>
    [RelayCommand]
    private void EnterMultiSelect()
    {
        SelectedNav = "students";
        Students.IsSelectMode = true;
    }

    [RelayCommand]
    private void FocusSearch()
    {
        SelectedNav = "students";
        Students.RequestSearchFocus();
    }

    [RelayCommand]
    private void RandomPick() => Dialogs.RandomPick();

    [RelayCommand]
    private void OpenTimer() => Dialogs.OpenTimer();


    /// <summary>顶栏铅笔按钮：修改班级名称与班主任</summary>
    [RelayCommand]
    private void EditClassName()
    {
        if (!Dialogs.EditClassName()) return;
        LoadSettings();
        Students.Refresh();
        ApplyNavigation(SelectedNav);
    }

    /// <summary>首次使用向导完成后刷新界面</summary>
    public void ReloadAfterSetup()
    {
        LoadSettings();
        ApplyNavigation("students");
    }

    private void ApplyNavigation(string nav)
    {
        switch (nav)
        {
            case "honor":
                CurrentPage = Honor;
                PageTitle = "光荣榜";
                PageSubtitle = "看看谁在闪闪发光";
                Honor.Refresh();
                break;
            case "rewards":
                CurrentPage = Rewards;
                PageTitle = "奖励兑换";
                PageSubtitle = "用积分换走心仪的小奖励";
                Rewards.Refresh();
                break;
            case "records":
                CurrentPage = Records;
                PageTitle = "积分记录";
                PageSubtitle = "每一分的来龙去脉都有据可查";
                Records.Refresh();
                break;
            case "settings":
                CurrentPage = Settings;
                PageTitle = "设置";
                PageSubtitle = "班级信息、加减分规则与数据管理";
                Settings.Refresh();
                break;
            case "dictation":
                CurrentPage = Dictation;
                PageTitle = "单词听写";
                PageSubtitle = "人教版词表，自动朗读，触屏也能用";
                Dictation.Refresh();
                break;
            default:
                CurrentPage = Students;
                PageTitle = "学生积分";
                PageSubtitle = "点一下头像就能加分或扣分";
                Students.Refresh();
                break;
        }

        UpdateHeader();
    }
}

using System.Windows.Media;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassManagementAssistant.ViewModels;

/// <summary>学生卡片视图模型（学生页 / 加减分面板 / 兑换选人共用）</summary>
public partial class StudentCardViewModel : ObservableObject
{
    public Student Model { get; }

    public StudentCardViewModel(Student model)
    {
        Model = model;
        _totalScore = model.TotalScore;
    }

    public long Id => Model.Id;
    public string Name => Model.Name;
    public string StudentNo => Model.StudentNo;
    public string GroupName => Model.GroupName;
    public string Gender => Model.Gender;
    public int AvatarSeed => Model.AvatarSeed;

    public string Initial => string.IsNullOrWhiteSpace(Model.Name)
        ? "?"
        : Model.Name.Trim()[..1];

    public string DisplayNo => string.IsNullOrWhiteSpace(Model.StudentNo) ? "—" : Model.StudentNo;

    public string GroupText => string.IsNullOrWhiteSpace(Model.GroupName) ? "未分组" : Model.GroupName;

    /// <summary>头像纯色底，按种子固定</summary>
    public Brush AvatarBrush => AvatarPalette.Get(Model.AvatarSeed);

    [ObservableProperty]
    private int _totalScore;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private int _praiseCount;

    [ObservableProperty]
    private int _improveCount;

    [ObservableProperty]
    private int _periodScore;

    /// <summary>加分合计（分数条左侧）</summary>
    [ObservableProperty]
    private int _praisePoints;

    /// <summary>减分合计（分数条右侧，正数存放）</summary>
    [ObservableProperty]
    private int _improvePoints;

    public string PraiseText => PraisePoints > 0 ? $"+{PraisePoints}" : "0";

    public string ImproveText => ImprovePoints > 0 ? $"-{ImprovePoints}" : "0";

    partial void OnPraisePointsChanged(int value) => OnPropertyChanged(nameof(PraiseText));

    partial void OnImprovePointsChanged(int value) => OnPropertyChanged(nameof(ImproveText));

    public void SyncFromModel()
    {
        Model.TotalScore = TotalScore;
    }
}

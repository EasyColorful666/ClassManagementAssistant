using System.Collections.ObjectModel;
using System.Windows.Media;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassManagementAssistant.ViewModels;

/// <summary>一次加减分操作（可整体撤销）</summary>
public class RecentOperation
{
    public string Title { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public int Delta { get; init; }
    public List<long> RecordIds { get; init; } = new();
    public string DeltaText => Delta > 0 ? $"+{Delta}" : Delta.ToString();
}

/// <summary>加减分面板</summary>
public partial class ScorePanelViewModel : ObservableObject
{
    public IReadOnlyList<StudentCardViewModel> Targets { get; }

    public ObservableCollection<ScoreRule> PraiseRules { get; } = new();
    public ObservableCollection<ScoreRule> ImproveRules { get; } = new();
    public ObservableCollection<RecentOperation> Recent { get; } = new();

    [ObservableProperty]
    private int _customValue = 1;

    [ObservableProperty]
    private bool _customIsPraise = true;

    [ObservableProperty]
    private string _remark = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private int _totalDelta;

    [ObservableProperty]
    private int _operationCount;

    [ObservableProperty]
    private int _headerScore;

    public ScorePanelViewModel(IReadOnlyList<StudentCardViewModel> targets)
    {
        Targets = targets;

        foreach (var rule in ScoreRepository.GetRules())
        {
            if (rule.Category == ScoreCategory.Praise) PraiseRules.Add(rule);
            else ImproveRules.Add(rule);
        }

        HeaderScore = targets.Sum(t => t.TotalScore);
        StatusText = targets.Count == 1
            ? $"{targets[0].Name} · 当前 {targets[0].TotalScore} 分"
            : $"已选 {targets.Count} 名学生 · 合计 {targets.Sum(t => t.TotalScore)} 分";
    }

    public bool IsSingle => Targets.Count == 1;

    public StudentCardViewModel? Single => Targets.Count == 1 ? Targets[0] : null;

    public string HeaderTitle => IsSingle ? Targets[0].Name : $"{Targets.Count} 名学生";

    public string HeaderInitial => IsSingle ? Targets[0].Initial : Targets.Count.ToString();

    public string HeaderSub => IsSingle
        ? $"学号 {Targets[0].DisplayNo} · {Targets[0].GroupText}"
        : "批量加减分，将同时作用于全部选中学生";

    public Brush HeaderBrush => IsSingle ? Targets[0].AvatarBrush : new SolidColorBrush(Color.FromRgb(0x6C, 0x7B, 0xFF));

    // ---------------- 操作 ----------------

    [RelayCommand]
    private void ApplyRule(ScoreRule? rule)
    {
        if (rule is null) return;
        ApplyInternal(rule.Id, rule.Name, rule.Category, rule.Delta);
    }

    [RelayCommand]
    private void ApplyCustom()
    {
        var value = Math.Abs(CustomValue);
        if (value == 0)
        {
            StatusText = "请输入不为 0 的分值";
            return;
        }

        var delta = CustomIsPraise ? value : -value;
        var name = CustomIsPraise ? "自定义加分" : "自定义减分";
        ApplyInternal(null, name, CustomIsPraise ? ScoreCategory.Praise : ScoreCategory.Improve,
            delta, string.IsNullOrWhiteSpace(Remark) ? name : Remark.Trim());
    }

    private void ApplyInternal(long? ruleId, string ruleName, string category, int delta, string? remark = null)
    {
        var ids = ScoreRepository.Apply(Targets.Select(t => t.Id).ToList(), ruleId, ruleName, category, delta,
            remark ?? Remark.Trim());

        foreach (var t in Targets)
        {
            t.TotalScore += delta;
            if (delta > 0) t.PraisePoints += delta;
            else t.ImprovePoints += -delta;

            if (category == ScoreCategory.Praise) t.PraiseCount++;
            else if (category == ScoreCategory.Improve) t.ImproveCount++;
        }

        Recent.Insert(0, new RecentOperation
        {
            Title = ruleName,
            Detail = $"{DateTime.Now:HH:mm:ss} · {Targets.Count} 人",
            Delta = delta,
            RecordIds = ids
        });

        while (Recent.Count > 20) Recent.RemoveAt(Recent.Count - 1);

        TotalDelta += delta;
        OperationCount += 1;
        HeaderScore = Targets.Sum(t => t.TotalScore);
        StatusText = $"{ruleName} {delta:+#;-#;0} 分已记录 · {Targets.Sum(t => t.TotalScore)} 分";

        if (!string.IsNullOrWhiteSpace(Remark))
            Remark = string.Empty;

        RevokeCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRevoke))]
    private void Revoke()
    {
        if (Recent.Count == 0) return;
        var last = Recent[0];

        foreach (var id in last.RecordIds)
            ScoreRepository.Revoke(id);

        var perStudent = last.RecordIds.Count == 0 ? 0 : last.Delta;
        foreach (var t in Targets)
        {
            t.TotalScore -= perStudent;
            if (perStudent > 0) t.PraisePoints = Math.Max(0, t.PraisePoints - perStudent);
            else if (perStudent < 0) t.ImprovePoints = Math.Max(0, t.ImprovePoints + perStudent);
        }

        Recent.RemoveAt(0);
        TotalDelta -= last.Delta;
        OperationCount = Math.Max(0, OperationCount - 1);
        HeaderScore = Targets.Sum(t => t.TotalScore);
        StatusText = $"已撤销「{last.Title}」";
        RevokeCommand.NotifyCanExecuteChanged();
    }

    private bool CanRevoke() => Recent.Count > 0;

    [RelayCommand]
    private void QuickPraise(object? value)
    {
        if (value is null) return;
        var n = Convert.ToInt32(value);
        ApplyInternal(null, $"快捷加分 +{n}", ScoreCategory.Praise, n);
    }

    [RelayCommand]
    private void QuickImprove(object? value)
    {
        if (value is null) return;
        var n = Convert.ToInt32(value);
        ApplyInternal(null, $"快捷减分 -{n}", ScoreCategory.Improve, -n);
    }
}

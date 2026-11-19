using System.Collections.ObjectModel;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassManagementAssistant.ViewModels;

/// <summary>积分流水页</summary>
public partial class RecordsViewModel : ObservableObject
{
    public ObservableCollection<ScoreRecord> Records { get; } = new();
    public ObservableCollection<string> Periods { get; } = new() { "全部", "今日", "本周", "本月" };
    public ObservableCollection<string> Categories { get; } = new() { "全部", "表扬", "待改进", "兑换" };

    [ObservableProperty]
    private string _selectedPeriod = "全部";

    [ObservableProperty]
    private string _selectedCategory = "全部";

    [ObservableProperty]
    private string _keyword = string.Empty;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    private int _gainedSum;

    [ObservableProperty]
    private int _lostSum;

    partial void OnSelectedPeriodChanged(string value) => Refresh();
    partial void OnSelectedCategoryChanged(string value) => Refresh();
    partial void OnKeywordChanged(string value) => Refresh();

    public void Refresh()
    {
        var (from, to) = GetRange(SelectedPeriod);
        var category = SelectedCategory == "全部" ? null : SelectedCategory;
        var list = ScoreRepository.GetRecords(from, to, category: category, limit: 2000);

        if (!string.IsNullOrWhiteSpace(Keyword))
        {
            var kw = Keyword.Trim();
            list = list.Where(r => r.StudentName.Contains(kw, StringComparison.OrdinalIgnoreCase)
                                   || r.RuleName.Contains(kw, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        Records.Clear();
        foreach (var r in list) Records.Add(r);

        TotalCount = list.Count;
        GainedSum = list.Where(r => r.Delta > 0).Sum(r => r.Delta);
        LostSum = list.Where(r => r.Delta < 0).Sum(r => r.Delta);
    }

    private static (DateTime? From, DateTime? To) GetRange(string period)
    {
        var today = DateTime.Today;
        var endOfToday = today.AddDays(1).AddSeconds(-1);
        return period switch
        {
            "今日" => (today, endOfToday),
            "本周" => (today.AddDays(-(((int)today.DayOfWeek + 6) % 7)), endOfToday),
            "本月" => (new DateTime(today.Year, today.Month, 1), endOfToday),
            _ => (null, null)
        };
    }

    [RelayCommand]
    private void Revoke(ScoreRecord? record)
    {
        if (record is null) return;
        if (!Dialogs.Confirm(
                $"撤销这条记录？\n{record.StudentName} · {record.RuleName} {record.DeltaText} 分\n撤销后学生积分会同步回滚。",
                "撤销记录"))
            return;

        ScoreRepository.Revoke(record.Id);
        Refresh();
    }

    [RelayCommand]
    private void RefreshData() => Refresh();

    [RelayCommand]
    private void ExportExcel() => Dialogs.ExportExcel();
}

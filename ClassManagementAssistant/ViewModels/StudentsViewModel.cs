using System.Collections.ObjectModel;
using System.ComponentModel;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassManagementAssistant.ViewModels;

/// <summary>学生（量化分）页面</summary>
public partial class StudentsViewModel : ObservableObject
{
    public ObservableCollection<StudentCardViewModel> Students { get; } = new();
    public ObservableCollection<string> Groups { get; } = new();

    /// <summary>右侧「按姓氏查找」索引，A→Z 分组</summary>
    public ObservableCollection<SurnameGroupViewModel> SurnameGroups { get; } = new();

    public const string AllGroup = "全部";

    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    private string _selectedGroup = AllGroup;

    /// <summary>students = 按积分排序；groups = 按小组聚合排序</summary>
    [ObservableProperty]
    private string _viewMode = "students";

    [ObservableProperty]
    private bool _isSelectMode;

    [ObservableProperty]
    private int _selectedCount;

    [ObservableProperty]
    private int _studentCount;

    [ObservableProperty]
    private int _classTotalScore;

    [ObservableProperty]
    private int _todayGained;

    [ObservableProperty]
    private string _searchPlaceholder = "搜索姓名";

    /// <summary>右侧姓氏查找栏是否展开</summary>
    [ObservableProperty]
    private bool _isSurnamePanelOpen;

    /// <summary>当前选中的姓氏（空=不筛选）</summary>
    [ObservableProperty]
    private string? _selectedSurname;

    [ObservableProperty]
    private string _surnameSummary = "共 0 个姓氏";

    public bool HasSurnameFilter => !string.IsNullOrEmpty(SelectedSurname);

    public void Refresh()
    {
        var keyword = string.IsNullOrWhiteSpace(FilterText) ? null : FilterText.Trim();
        var group = SelectedGroup == AllGroup ? null : SelectedGroup;

        var list = StudentRepository.GetAll(keyword: keyword, group: group);

        // 姓氏筛选
        if (!string.IsNullOrEmpty(SelectedSurname))
            list = list.Where(x => SurnameOf(x.Name) == SelectedSurname).ToList();

        var stats = ScoreRepository.GetStats();
        var pointStats = ScoreRepository.GetPointStats();

        if (ViewMode == "groups")
        {
            // 小组视图：先按小组，再按姓氏拼音 A→Z
            list = list
                .OrderBy(x => string.IsNullOrWhiteSpace(x.GroupName) ? "zzz" : x.GroupName)
                .ThenBy(x => x.Name, PinyinSort.NameComparer)
                .ToList();
        }
        else
        {
            // 学生视图：按姓氏首字母 A→Z
            list = list.OrderBy(x => x.Name, PinyinSort.NameComparer).ToList();
        }

        // 重建集合（学生数量级很小，直接重建最省心）
        Students.Clear();
        foreach (var s in list)
        {
            var card = new StudentCardViewModel(s);
            if (stats.TryGetValue(s.Id, out var st))
            {
                card.PraiseCount = st.Praise;
                card.ImproveCount = st.Improve;
            }
            if (pointStats.TryGetValue(s.Id, out var pt))
            {
                card.PraisePoints = pt.Plus;
                card.ImprovePoints = pt.Minus;
            }
            card.PropertyChanged += OnCardPropertyChanged;
            Students.Add(card);
        }

        LoadGroups();
        UpdateSummary();
        SelectedCount = Students.Count(x => x.IsSelected);

        if (IsSurnamePanelOpen) RebuildSurnames();
        OnPropertyChanged(nameof(EmptyHint));
    }

    /// <summary>取姓氏（姓名首字）</summary>
    public static string SurnameOf(string? name)
    {
        var text = (name ?? string.Empty).Trim();
        return text.Length == 0 ? string.Empty : text[..1];
    }

    /// <summary>重建右侧姓氏索引：按拼音 A→Z 分组</summary>
    private void RebuildSurnames()
    {
        var group = SelectedGroup == AllGroup ? null : SelectedGroup;
        var all = StudentRepository.GetAll(group: group);

        var chips = all
            .Select(s => SurnameOf(s.Name))
            .Where(s => s.Length > 0)
            .GroupBy(s => s)
            .Select(g => (Surname: g.Key, Count: g.Count()))
            .OrderBy(x => x.Surname, PinyinSort.NameComparer)
            .ToList();

        SurnameGroups.Clear();
        foreach (var item in chips)
        {
            var letter = PinyinSort.InitialOf(item.Surname).ToString();
            var target = SurnameGroups.FirstOrDefault(g => g.Letter == letter);
            if (target is null)
            {
                target = new SurnameGroupViewModel { Letter = letter };
                SurnameGroups.Add(target);
            }
            target.Items.Add(new SurnameChipViewModel
            {
                Surname = item.Surname,
                Count = item.Count,
                IsSelected = item.Surname == SelectedSurname
            });
        }

        // 保证 A→Z 顺序（非中文姓名归到最后）
        var ordered = SurnameGroups
            .OrderBy(g => g.Letter == "#" ? "ZZZ" : g.Letter, StringComparer.Ordinal)
            .ToList();
        SurnameGroups.Clear();
        foreach (var g in ordered) SurnameGroups.Add(g);

        SurnameSummary = chips.Count == 0 ? "还没有学生" : $"共 {chips.Count} 个姓氏";
    }

    /// <summary>正在同步下拉框选项（此时的属性变化不触发重刷，避免死循环）</summary>
    private bool _syncingGroups;

    /// <summary>
    /// 刷新小组下拉框。
    /// 注意：绝对不能每次 Refresh 都 Clear 一遍——ItemSource 一清空，
    /// ComboBox 会立刻把选中项置空并回写到 SelectedGroup，表现就是"点了没反应、选不中"。
    /// 所以只有选项真的变了才重建，并且重建后把原来的选中项放回去。
    /// </summary>
    private void LoadGroups()
    {
        // 先按小组序号（第一/第二…），没有序号的再按拼音；
        // 直接按拼音排会把"第一小组"甩到最后（一 = yi），看着别扭
        var groups = PinyinSort.OrderGroups(StudentRepository.GetGroups()
            .Where(g => !string.IsNullOrWhiteSpace(g)));

        var desired = new List<string> { AllGroup };
        desired.AddRange(groups);

        if (!desired.SequenceEqual(Groups))
        {
            var keep = SelectedGroup;

            _syncingGroups = true;
            try
            {
                Groups.Clear();
                foreach (var g in desired) Groups.Add(g);
            }
            finally
            {
                _syncingGroups = false;
            }

            if (!string.Equals(keep, SelectedGroup)) SelectedGroup = keep;
        }

        if (!Groups.Contains(SelectedGroup)) SelectedGroup = AllGroup;
    }

    private void OnCardPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(StudentCardViewModel.IsSelected))
            SelectedCount = Students.Count(x => x.IsSelected);
    }

    private void UpdateSummary()
    {
        StudentCount = Students.Count;
        ClassTotalScore = Students.Sum(x => x.TotalScore);
        var today = ScoreRepository.GetRecords(DateTime.Today, DateTime.Now.AddDays(1), limit: 5000);
        TodayGained = today.Where(r => r.Delta > 0).Sum(r => r.Delta);
    }

    partial void OnFilterTextChanged(string value) => Refresh();

    partial void OnSelectedGroupChanged(string value)
    {
        // 选项重建过程中 ComboBox 可能推来 null，等重建结束再由 LoadGroups 兜底
        if (_syncingGroups) return;

        if (string.IsNullOrEmpty(value))
        {
            SelectedGroup = AllGroup;
            return;
        }

        Refresh();
    }

    partial void OnViewModeChanged(string value) => Refresh();

    partial void OnSelectedSurnameChanged(string? value)
    {
        OnPropertyChanged(nameof(HasSurnameFilter));
        Refresh();
    }

    partial void OnIsSurnamePanelOpenChanged(bool value)
    {
        if (value) RebuildSurnames();
    }

    /// <summary>展开 / 收起右侧姓氏查找栏</summary>
    [RelayCommand]
    private void ToggleSurnamePanel() => IsSurnamePanelOpen = !IsSurnamePanelOpen;

    [RelayCommand]
    private void CloseSurnamePanel() => IsSurnamePanelOpen = false;

    /// <summary>点姓氏按钮：已选中则取消，否则按该姓氏筛选</summary>
    [RelayCommand]
    private void PickSurname(SurnameChipViewModel? chip)
    {
        if (chip is null) return;
        SelectedSurname = SelectedSurname == chip.Surname ? null : chip.Surname;
    }

    [RelayCommand]
    private void ClearSurname() => SelectedSurname = null;

    public event Action? SearchFocusRequested;

    public void RequestSearchFocus() => SearchFocusRequested?.Invoke();

    partial void OnIsSelectModeChanged(bool value)
    {
        if (!value)
        {
            foreach (var s in Students) s.IsSelected = false;
            SelectedCount = 0;
        }
    }

    // ---------------- 命令 ----------------

    [RelayCommand]
    private void AddStudent()
    {
        if (Dialogs.EditStudent(null))
            Refresh();
    }

    [RelayCommand]
    private void EditStudent(StudentCardViewModel? card)
    {
        if (card is null) return;
        if (Dialogs.EditStudent(card.Model))
            Refresh();
    }

    [RelayCommand]
    private void DeleteStudent(StudentCardViewModel? card)
    {
        if (card is null) return;
        if (!Dialogs.Confirm($"确定要删除学生「{card.Name}」吗？\n该学生的所有积分记录和兑换记录都会一并删除，且无法恢复。",
                "删除学生"))
            return;

        StudentRepository.Delete(card.Id);
        Refresh();
    }

    [RelayCommand]
    private void BatchImport()
    {
        var result = Dialogs.ImportStudents();
        if (result is { Count: > 0 })
        {
            StudentRepository.AddRange(result);
            Refresh();
        }
    }

    [RelayCommand]
    private void OpenScore(StudentCardViewModel? card)
    {
        if (card is null) return;

        if (IsSelectMode)
        {
            card.IsSelected = !card.IsSelected;
            return;
        }

        Dialogs.ScorePanel(new[] { card });
        Refresh();
    }

    [RelayCommand]
    private void BatchScore()
    {
        var targets = Students.Where(x => x.IsSelected).ToList();
        if (targets.Count == 0)
        {
            Dialogs.Info("请先勾选需要加减分的学生。", "批量加减分");
            return;
        }

        Dialogs.ScorePanel(targets);
        Refresh();
    }

    [RelayCommand]
    private void ToggleSelectMode() => IsSelectMode = !IsSelectMode;

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var s in Students) s.IsSelected = true;
        SelectedCount = Students.Count;
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var s in Students) s.IsSelected = false;
        SelectedCount = 0;
    }

    [RelayCommand]
    private void RefreshData() => Refresh();

    [RelayCommand]
    private void ExportExcel() => Dialogs.ExportExcel();

    public string EmptyHint => HasSurnameFilter
        ? $"没有姓「{SelectedSurname}」的学生"
        : string.IsNullOrWhiteSpace(FilterText) && SelectedGroup == AllGroup
            ? "还没有学生，点击右上角「添加学生」或「批量导入」开始吧"
            : "没有找到符合条件的学生";
}

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassManagementAssistant.ViewModels;

/// <summary>姓氏索引里的一个姓氏按钮</summary>
public partial class SurnameChipViewModel : ObservableObject
{
    public string Surname { get; init; } = string.Empty;
    public int Count { get; init; }

    public string CountText => Count.ToString();

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>一个拼音首字母分组（A-Z）</summary>
public class SurnameGroupViewModel
{
    public string Letter { get; init; } = "#";
    public ObservableCollection<SurnameChipViewModel> Items { get; } = new();
}

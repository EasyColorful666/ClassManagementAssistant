using CommunityToolkit.Mvvm.ComponentModel;

namespace ClassManagementAssistant.ViewModels;

/// <summary>
/// 批量导入时的一行：五种项目各一个输入框，留空即用默认值。
/// </summary>
public sealed partial class ImportRowViewModel : ObservableObject
{
    /// <summary>行号（从 1 开始），增删行时由窗口重新编号</summary>
    [ObservableProperty]
    private int _number;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _groupName = string.Empty;

    /// <summary>已有加分（正数），留空按 0 处理</summary>
    [ObservableProperty]
    private string _plus = string.Empty;

    /// <summary>已有扣分（正数），留空按 0 处理</summary>
    [ObservableProperty]
    private string _minus = string.Empty;

    /// <summary>整行都空着就跳过，不算一次填写</summary>
    public bool HasContent =>
        !string.IsNullOrWhiteSpace(Name) ||
        !string.IsNullOrWhiteSpace(GroupName) ||
        !string.IsNullOrWhiteSpace(Plus) ||
        !string.IsNullOrWhiteSpace(Minus);

    public void Clear()
    {
        Name = string.Empty;
        GroupName = string.Empty;
        Plus = string.Empty;
        Minus = string.Empty;
    }

    public void Fill(string name, string groupName, string plus, string minus)
    {
        Name = name;
        GroupName = groupName;
        Plus = plus;
        Minus = minus;
    }

    /// <summary>按列号写值（0=姓名 1=小组 2=加分 3=扣分）</summary>
    public void SetColumn(int column, string value)
    {
        switch (column)
        {
            case 0: Name = value; break;
            case 1: GroupName = value; break;
            case 2: Plus = value; break;
            case 3: Minus = value; break;
        }
    }
}

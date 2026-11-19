using System.Globalization;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 中文姓名排序：使用 zh-CN 排序规则（拼音序），即按姓氏首字母 A→Z 排列。
/// 英文/数字姓名按字符序参与排序。
/// </summary>
public static class PinyinSort
{
    private static readonly CompareInfo Info =
        CultureInfo.GetCultureInfo("zh-CN").CompareInfo;

    /// <summary>姓名比较器（拼音升序，忽略大小写）</summary>
    public static readonly IComparer<string> NameComparer =
        Comparer<string>.Create((a, b) => Compare(a, b));

    public static int Compare(string? a, string? b)
    {
        a ??= string.Empty;
        b ??= string.Empty;
        return Info.Compare(a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreWidth);
    }

    /// <summary>取姓氏（首字）的拼音首字母 A-Z；非中文返回 #</summary>
    public static char InitialOf(string? name)
    {
        var text = (name ?? string.Empty).Trim();
        if (text.Length == 0) return '#';

        var ch = text[0];
        if (ch >= 'a' && ch <= 'z') return char.ToUpperInvariant(ch);
        if (ch >= 'A' && ch <= 'Z') return ch;

        // 取一个基准字母，逐个汉字比较拼音序，落在哪个字母区间就是哪个首字母
        const string anchors = "阿八嚓哒妸发旮哈讥咔垃妈拿噢趴期然撒塌挖昔压匝";
        const string letters = "ABCDEFGHJKLMNOPQRSTWXYZ";

        var index = -1;
        for (var i = 0; i < anchors.Length; i++)
        {
            if (Compare(ch.ToString(), anchors[i].ToString()) >= 0) index = i;
            else break;
        }

        return index < 0 || index >= letters.Length ? '#' : letters[index];
    }
}

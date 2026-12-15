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

    /// <summary>
    /// 小组名排序：先按名字里的序号（第一/2/十二…），没有序号再按拼音。
    /// 纯拼音排序会把"第一小组"排到最后（一=yi），看着很别扭。
    /// </summary>
    public static List<string> OrderGroups(IEnumerable<string> groups)
    {
        var items = new List<(string Group, int Number, string Suffix)>();
        foreach (var group in groups)
        {
            var (number, rest) = GroupKey(group);
            items.Add((group, number, rest));
        }

        return items
            .OrderBy(i => i.Number)
            .ThenBy(i => i.Suffix, NameComparer)
            .Select(i => i.Group)
            .ToList();
    }

    private static (int Number, string Suffix) GroupKey(string name)
    {
        var text = (name ?? string.Empty).Trim();
        var start = 0;

        // 允许前缀"第"
        if (text.StartsWith('第')) start = 1;

        var (number, length) = ReadNumber(text, start);
        if (number <= 0) return (int.MaxValue, text);

        return (number, text[(start + length)..]);
    }

    /// <summary>从 text[offset] 读一个序号：阿拉伯数字，或一~九十九的中文数字</summary>
    private static (int Value, int Length) ReadNumber(string text, int offset)
    {
        var i = offset;
        var digits = 0;
        while (i < text.Length && char.IsDigit(text[i]))
        {
            digits = digits * 10 + (text[i] - '0');
            i++;
        }

        if (i > offset) return (digits, i - offset);
        if (i >= text.Length) return (0, 0);

        // 中文数字
        var value = 0;
        var consumed = 0;
        while (i < text.Length)
        {
            var n = text[i] switch
            {
                '一' => 1, '二' => 2, '三' => 3, '四' => 4, '五' => 5,
                '六' => 6, '七' => 7, '八' => 8, '九' => 9, _ => 0
            };

            if (n > 0)
            {
                if (consumed > 0 && text[i - 1] == '十') value += n;
                else value = value == 0 ? n : value * 10 + n;
                consumed++;
                i++;
                continue;
            }

            if (text[i] == '十')
            {
                value = value == 0 ? 10 : value * 10;
                consumed++;
                i++;
                continue;
            }

            break;
        }

        return consumed == 0 ? (0, 0) : (value, consumed);
    }
}
using System.Globalization;
using ClassManagementAssistant.Models;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 学生名单文本解析（首次向导、批量导入共用）。
/// 每行：姓名 [学号] [小组] [+加分] [-扣分]
/// 带 + / - 前缀的数字识别为预设积分，避免和纯数字学号混淆。
/// </summary>
public static class StudentListParser
{
    private static readonly char[] Separators = { ',', '，', '\t', ' ' };

    public static List<Student> Parse(string? text, int defaultPlus = 0, int defaultMinus = 0)
    {
        var list = new List<Student>();
        if (string.IsNullOrWhiteSpace(text)) return list;

        var seed = 0;

        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;

            var parts = line
                .Split(Separators, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => p.Length > 0)
                .ToArray();

            if (parts.Length == 0) continue;

            var fields = new List<string>();
            var plus = 0;
            var minus = 0;
            var hasExplicitScore = false;

            foreach (var token in parts.Skip(1))
            {
                if (TryParseSigned(token, out var value))
                {
                    hasExplicitScore = true;
                    if (value >= 0) plus = value;
                    else minus = -value;
                }
                else
                {
                    fields.Add(token);
                }
            }

            // 整行都没写分数时才套用默认值，避免覆盖学生各自的真实分数
            if (!hasExplicitScore)
            {
                plus = Math.Abs(defaultPlus);
                minus = Math.Abs(defaultMinus);
            }

            list.Add(new Student
            {
                Name = parts[0],
                StudentNo = fields.Count > 0 ? fields[0] : string.Empty,
                GroupName = fields.Count > 1 ? fields[1] : string.Empty,
                Gender = "男",
                AvatarSeed = seed++ % AvatarPalette.Count,
                CreatedAt = DateTime.Now,
                InitPlus = plus,
                InitMinus = minus
            });
        }

        return list;
    }

    /// <summary>识别 "+12" / "-3" 这类带符号的分值</summary>
    private static bool TryParseSigned(string token, out int value)
    {
        value = 0;
        if (token.Length < 2) return false;

        var sign = token[0];
        var positive = sign is '+' or '＋';
        if (!positive && sign is not ('-' or '－')) return false;

        if (!int.TryParse(token[1..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return false;

        value = positive ? Math.Abs(n) : -Math.Abs(n);
        return true;
    }

    /// <summary>解析界面上的"默认加分 / 默认扣分"输入框</summary>
    public static int ParseNonNegative(string? text)
    {
        var raw = (text ?? string.Empty).Trim().TrimStart('+', '-', '＋', '－').Trim();
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return 0;
        return Math.Abs(n);
    }
}

using System.Windows.Media;

namespace ClassManagementAssistant.Services;

/// <summary>学生头像配色池：按种子取固定纯色，保证同一学生每次显示一致</summary>
public static class AvatarPalette
{
    private static readonly string[] Colors =
    {
        "#4C8DF6", // 蓝
        "#F0913E", // 橙
        "#43B581", // 绿
        "#EC6A88", // 玫红
        "#8B7BF0", // 紫
        "#2FB3C4", // 青
        "#D9A21B", // 金
        "#5AA9E6", // 天蓝
        "#E07A5F", // 陶土
        "#7A8CA8"  // 灰蓝
    };

    private static readonly Dictionary<int, Brush> Cache = new();

    public static int Count => Colors.Length;

    /// <summary>纯色头像底色</summary>
    public static Brush Get(int seed)
    {
        var index = ((seed % Colors.Length) + Colors.Length) % Colors.Length;
        lock (Cache)
        {
            if (Cache.TryGetValue(index, out var cached)) return cached;

            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(Colors[index]));
            brush.Freeze();
            Cache[index] = brush;
            return brush;
        }
    }

    /// <summary>随机种子（新增学生时用）</summary>
    public static int RandomSeed() => System.Random.Shared.Next(Colors.Length);

    /// <summary>取姓名首字（中文取第一个字，英文取首字母大写）</summary>
    public static string InitialOf(string? name)
    {
        var text = (name ?? string.Empty).Trim();
        if (text.Length == 0) return "?";
        var ch = text[0];
        return char.IsLower(ch) ? char.ToUpperInvariant(ch).ToString() : ch.ToString();
    }
}

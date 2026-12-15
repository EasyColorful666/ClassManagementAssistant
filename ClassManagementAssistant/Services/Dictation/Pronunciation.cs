using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClassManagementAssistant.Services.Dictation;

/// <summary>
/// 朗读文本规范化：把缩写、字母组合、特殊读法改写成语音引擎能读准的"拼读文本"。
/// 例如 US → "you ess"，WHO → "double you aitch oh"，Mr → "mister"。
/// 这一步对 TTS 的准确度影响最大——不做的话 espeak/SAPI 会把 US 读成 /ʌs/、WHO 读成 /huː/。
/// </summary>
public static partial class Pronunciation
{
    private static readonly Dictionary<string, string> Letters = new(StringComparer.OrdinalIgnoreCase)
    {
        ["a"] = "ay",       ["b"] = "bee",   ["c"] = "see",   ["d"] = "dee",
        ["e"] = "ee",       ["f"] = "eff",   ["g"] = "gee",   ["h"] = "aitch",
        ["i"] = "eye",      ["j"] = "jay",   ["k"] = "kay",   ["l"] = "ell",
        ["m"] = "em",       ["n"] = "en",    ["o"] = "oh",    ["p"] = "pee",
        ["q"] = "cue",      ["r"] = "ar",    ["s"] = "ess",   ["t"] = "tee",
        ["u"] = "you",      ["v"] = "vee",   ["w"] = "double you", ["x"] = "ex",
        ["y"] = "why",      ["z"] = "zee"
    };

    /// <summary>
    /// 缩写表：**区分大小写**。
    /// 必须区分，否则 "it" 会被读成 "eye tee"、"us" 被读成 "you ess"、"am" 被读成 "ay em"。
    /// </summary>
    private static readonly Dictionary<string, string> Abbrev = new(StringComparer.Ordinal)
    {
        // —— 国家 / 组织 / 机构 ——
        ["US"] = "you ess",
        ["USA"] = "you ess ay",
        ["UK"] = "you kay",
        ["UN"] = "you en",
        ["WHO"] = "double you aitch oh",
        ["PRC"] = "pee ar see",
        ["PLA"] = "pee ell ay",
        ["CCTV"] = "see see tee vee",
        ["BBC"] = "bee bee see",
        ["CNN"] = "see en en",
        ["NBA"] = "en bee ay",
        ["CBA"] = "see bee ay",
        ["FIFA"] = "fee fah",
        ["RMB"] = "ar em bee",
        ["HSK"] = "aitch ess kay",
        ["CPC"] = "see pee see",

        // —— 时间 ——
        ["AM"] = "ay em",
        ["PM"] = "pee em",
        ["BCE"] = "bee see ee",
        ["CE"] = "see ee",
        ["AD"] = "ay dee",

        // —— 生活 / 学科 / 技术 ——
        ["TV"] = "tee vee",
        ["DVD"] = "dee vee dee",
        ["CD"] = "see dee",
        ["PE"] = "pee ee",
        ["P.E."] = "pee ee",
        ["IT"] = "eye tee",
        ["AI"] = "ay eye",
        ["VR"] = "vee ar",
        ["AR"] = "ay ar",
        ["PC"] = "pee see",
        ["ATM"] = "ay tee em",
        ["VIP"] = "vee eye pee",
        ["DNA"] = "dee en ay",
        ["GPS"] = "gee pee ess",
        ["IQ"] = "eye cue",
        ["EQ"] = "ee cue",
        ["ID"] = "eye dee",
        ["PDF"] = "pee dee eff",
        ["PPT"] = "pee pee tee",
        ["CEO"] = "see ee oh",
        ["SOS"] = "ess oh ess",
        ["UFO"] = "you eff oh",
        ["OK"] = "oh kay",
        ["PK"] = "pee kay",
        ["DIY"] = "dee eye why",
        ["APP"] = "ay pee pee"
    };

    /// <summary>普通词表：不区分大小写，都是不会被误伤的词。</summary>
    private static readonly Dictionary<string, string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Mr"] = "mister",
        ["Mrs"] = "missus",
        ["Ms"] = "miz",
        ["Dr"] = "doctor",
        ["vs"] = "versus",
        ["etc"] = "et cetera",
        ["okay"] = "oh kay",
        ["a.m."] = "ay em",
        ["p.m."] = "pee em",
        ["e.g."] = "for example",
        ["i.e."] = "that is",
        ["kg"] = "kay gee",
        ["km"] = "kay em",
        ["cm"] = "see em",
        ["mm"] = "em em",
        ["ml"] = "em ell",
        ["e-mail"] = "ee mail",
        ["email"] = "ee mail",
        ["read"] = "reed",
        ["use"] = "yooze",
        ["live"] = "liv"
    };

    private static readonly Dictionary<string, string> Overrides = new(StringComparer.Ordinal);

    [GeneratedRegex(@"^[A-Za-z]+$")]
    private static partial Regex PureLetters();

    public static void Load(string? jsonPath)
    {
        Overrides.Clear();
        if (string.IsNullOrEmpty(jsonPath) || !File.Exists(jsonPath)) return;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(jsonPath), new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
            foreach (var p in doc.RootElement.EnumerateObject())
            {
                if (p.Value.ValueKind == JsonValueKind.String)
                {
                    var v = p.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(v)) Overrides[p.Name] = v!;
                }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[警告] pronunciation.json 解析失败：{ex.Message}");
        }
    }

    /// <summary>把词条转成实际送给 TTS 的文本。</summary>
    public static string ToSpeakable(string word, string? speakAs = null)
    {
        if (!string.IsNullOrWhiteSpace(speakAs)) return speakAs!.Trim();

        var trimmed = word.Trim();
        if (trimmed.Length == 0) return trimmed;

        // 单独一个 "a" 要读字母音 /eɪ/；短语里的 a 仍读 /ə/
        if (trimmed.Equals("a", StringComparison.OrdinalIgnoreCase)) return "ay";

        // 短语按空格切分，逐词处理（如 "look at"、"You're welcome"）
        if (trimmed.Contains(' '))
        {
            var parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                               .Select(ResolveToken)
                               .Where(p => p.Length > 0);
            return string.Join(' ', parts);
        }

        return ResolveToken(trimmed);
    }

    private static string ResolveToken(string token)
    {
        var raw = token.Trim();
        if (raw.Length == 0) return raw;

        // 去掉首尾标点（保留连字符与撇号）
        var core = raw.Trim('“', '”', '"', '\'', ',', ';', ':', '!', '?', '(', ')', '。', '，', '；');
        var trailingDot = core.EndsWith('.');
        var key = core.TrimEnd('.');

        if (key.Length == 0) return raw;

        // 带点的 "No." 才读 number，单独的 no 仍是"不"
        if (trailingDot && key.Equals("No", StringComparison.Ordinal)) return "number";
        if (trailingDot && key.Equals("St", StringComparison.Ordinal)) return "saint";

        // 1) 用户自定义（区分大小写）
        if (Overrides.TryGetValue(key, out var ov)) return ov;

        // 2) 缩写表（区分大小写）
        if (Abbrev.TryGetValue(key, out var ab)) return ab;

        // 3) 普通词表（不区分大小写）
        if (Words.TryGetValue(key, out var wd)) return wd;

        // 4) 纯字母缩写：全大写、2~4 个字母、不含元音 → 逐个字母读（BBC / GPS / CCTV / VR）
        if (PureLetters().IsMatch(key) && key.Length is >= 2 and <= 4 && key.All(char.IsUpper)
            && !key.Any(c => "aeiouAEIOU".Contains(c)))
        {
            return SpellOut(key);
        }

        return raw;
    }

    private static string SpellOut(string letters)
    {
        var sb = new StringBuilder();
        foreach (var c in letters)
        {
            if (Letters.TryGetValue(c.ToString(), out var name))
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(name);
            }
        }
        return sb.Length > 0 ? sb.ToString() : letters;
    }
}

using System.IO;
using System.Text.Json;

namespace ClassManagementAssistant.Services.Dictation;

public sealed class WordEntry
{
    public string Word { get; init; } = "";
    public string Chinese { get; init; } = "";
    /// <summary>可选：自定义朗读文本（用于特殊读音，如缩写、异读词）。</summary>
    public string? SpeakAs { get; init; }
    public string UnitName { get; set; } = "";

    public override string ToString() => Word;
}

public sealed class Unit
{
    public string Name { get; init; } = "";
    public List<WordEntry> Words { get; init; } = new();
}

public sealed class Textbook
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Edition { get; init; } = "";
    public string Grade { get; init; } = "";
    public int Sort { get; init; }
    public List<Unit> Units { get; init; } = new();

    public int WordCount => Units.Sum(u => u.Words.Count);

    public override string ToString() => $"{Name}（{WordCount} 词）";
}

public static class TextbookRepository
{
    public static List<Textbook> LoadAll(string dir)
    {
        var list = new List<Textbook>();
        if (!Directory.Exists(dir)) return list;

        foreach (var file in Directory.GetFiles(dir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                list.Add(Parse(File.ReadAllText(file)));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[警告] 教材文件解析失败：{Path.GetFileName(file)} → {ex.Message}");
            }
        }

        return list.OrderBy(t => t.Sort).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();
    }

    private static Textbook Parse(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        });
        var r = doc.RootElement;

        var book = new Textbook
        {
            Id = Str(r, "id"),
            Name = Str(r, "name"),
            Edition = Str(r, "edition"),
            Grade = Str(r, "grade"),
            Sort = r.TryGetProperty("sort", out var s) && s.TryGetInt32(out var si) ? si : 999
        };

        if (r.TryGetProperty("units", out var units) && units.ValueKind == JsonValueKind.Array)
        {
            foreach (var u in units.EnumerateArray())
            {
                var unit = new Unit { Name = Str(u, "name") };
                if (u.TryGetProperty("words", out var words) && words.ValueKind == JsonValueKind.Array)
                {
                    foreach (var w in words.EnumerateArray())
                    {
                        var entry = ParseWord(w);
                        if (entry is null) continue;
                        entry.UnitName = unit.Name;
                        unit.Words.Add(entry);
                    }
                }
                book.Units.Add(unit);
            }
        }

        return book;
    }

    private static WordEntry? ParseWord(JsonElement w)
    {
        switch (w.ValueKind)
        {
            // 紧凑写法：["hello", "你好"]
            case JsonValueKind.Array:
            {
                var arr = w.EnumerateArray().ToArray();
                if (arr.Length == 0) return null;
                return new WordEntry
                {
                    Word = arr[0].GetString() ?? "",
                    Chinese = arr.Length > 1 ? arr[1].GetString() ?? "" : "",
                    SpeakAs = arr.Length > 2 ? arr[2].GetString() : null
                };
            }
            // 完整写法：{"w":"hello","cn":"你好","say":"..."}
            case JsonValueKind.Object:
                return new WordEntry
                {
                    Word = Str(w, "w"),
                    Chinese = Str(w, "cn"),
                    SpeakAs = string.IsNullOrWhiteSpace(Str(w, "say")) ? null : Str(w, "say")
                };
            case JsonValueKind.String:
                return new WordEntry { Word = w.GetString() ?? "" };
            default:
                return null;
        }
    }

    private static string Str(JsonElement e, string name)
        => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}

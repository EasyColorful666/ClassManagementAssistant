namespace ClassManagementAssistant.Models;

/// <summary>加减分预设项（保存在 config.json 的 scoreRules 里）</summary>
public class ScoreRule
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>分值，表扬为正、待改进为负</summary>
    public int Delta { get; set; }
    /// <summary>Praise=表扬，Improve=待改进</summary>
    public string Category { get; set; } = ScoreCategory.Praise;
    public string Icon { get; set; } = "⭐";
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; } = true;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsPraise => Category == ScoreCategory.Praise;
}

public static class ScoreCategory
{
    public const string Praise = "表扬";
    public const string Improve = "待改进";
}

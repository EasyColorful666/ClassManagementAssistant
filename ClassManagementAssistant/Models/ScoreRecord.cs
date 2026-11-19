namespace ClassManagementAssistant.Models;

/// <summary>加减分流水</summary>
public class ScoreRecord
{
    public long Id { get; set; }
    public long StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string StudentNo { get; set; } = string.Empty;
    public long? RuleId { get; set; }
    public string RuleName { get; set; } = string.Empty;
    public string Category { get; set; } = ScoreCategory.Praise;
    public int Delta { get; set; }
    public string Remark { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public string DeltaText => Delta > 0 ? $"+{Delta}" : Delta.ToString();
}

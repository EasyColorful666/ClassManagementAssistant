namespace ClassManagementAssistant.Models;

/// <summary>奖品兑换记录</summary>
public class RedeemRecord
{
    public long Id { get; set; }
    public long StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public long RewardId { get; set; }
    public string RewardName { get; set; } = string.Empty;
    public string RewardIcon { get; set; } = "🎁";
    public int Cost { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

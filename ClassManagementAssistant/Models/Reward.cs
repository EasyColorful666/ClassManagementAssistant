namespace ClassManagementAssistant.Models;

/// <summary>可兑换奖品</summary>
public class Reward
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>所需积分</summary>
    public int Cost { get; set; }
    /// <summary>库存，-1 表示不限量</summary>
    public int Stock { get; set; }
    public string Icon { get; set; } = "🎁";
    public string Description { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

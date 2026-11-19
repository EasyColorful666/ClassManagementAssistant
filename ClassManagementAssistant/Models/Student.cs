namespace ClassManagementAssistant.Models;

/// <summary>学生实体</summary>
public class Student
{
    public long Id { get; set; }
    public string StudentNo { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Gender { get; set; } = "男";
    /// <summary>小组 / 小队名称</summary>
    public string GroupName { get; set; } = string.Empty;
    /// <summary>头像配色种子，用于生成固定渐变</summary>
    public int AvatarSeed { get; set; }
    /// <summary>累计积分（冗余字段，与流水同步维护）</summary>
    public int TotalScore { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public bool IsArchived { get; set; }

    // ---- 以下两项只在「新增学生」时携带，不写入 Student 表 ----

    /// <summary>新增时预设的加分合计（从班级优化大师同步时使用），会写成一条初始加分记录</summary>
    public int InitPlus { get; set; }

    /// <summary>新增时预设的扣分合计（正数），会写成一条初始扣分记录</summary>
    public int InitMinus { get; set; }
}

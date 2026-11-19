using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;

namespace ClassManagementAssistant.Services;

/// <summary>演示数据：仅在诊断/体验模式下使用</summary>
public static class DemoData
{
    public static void Seed()
    {
        if (StudentRepository.Count() > 0) return;

        var names = new[]
        {
            ("张小明", "01", "第一小组"),
            ("李小红", "02", "第一小组"),
            ("王小刚", "03", "第二小组"),
            ("赵小美", "04", "第二小组"),
            ("陈小乐", "05", "第三小组"),
            ("刘小虎", "06", "第三小组"),
            ("孙小雅", "07", "第四小组"),
            ("周小舟", "08", "第四小组")
        };

        var students = names.Select((n, i) => new Student
        {
            Name = n.Item1,
            StudentNo = n.Item2,
            GroupName = n.Item3,
            Gender = i % 2 == 0 ? "男" : "女",
            AvatarSeed = i,
            CreatedAt = DateTime.Now
        }).ToList();

        StudentRepository.AddRange(students);

        AppConfig.Save(c =>
        {
            c.ClassName = "三年二班";
            c.TeacherName = "王老师";
            c.FirstRunDone = true;
        });

        var all = StudentRepository.GetAll();
        var rules = ScoreRepository.GetRules();
        var praise = rules.Where(r => r.IsPraise).ToList();
        var improve = rules.Where(r => !r.IsPraise).ToList();
        var random = new Random(2026);

        foreach (var s in all)
        {
            var count = random.Next(2, 6);
            for (var i = 0; i < count; i++)
            {
                if (random.Next(3) == 0 && improve.Count > 0)
                {
                    var rule = improve[random.Next(improve.Count)];
                    ScoreRepository.Apply(new[] { s.Id }, rule.Id, rule.Name, rule.Category, rule.Delta);
                }
                else if (praise.Count > 0)
                {
                    var rule = praise[random.Next(praise.Count)];
                    ScoreRepository.Apply(new[] { s.Id }, rule.Id, rule.Name, rule.Category, rule.Delta);
                }
            }
        }
    }
}

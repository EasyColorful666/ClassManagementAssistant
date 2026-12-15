using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 应用配置：存放在数据目录下的 <c>config.json</c>，与班级数据（classdata.db）分离。
/// 首次运行会自动从旧版本的数据库 Setting 表迁移一次，之后只读写 JSON，用户可直接用记事本修改。
/// </summary>
public sealed class AppConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // 中文原样输出，不转成 \uXXXX
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly object Gate = new();

    private static AppConfig? _current;

    /// <summary>配置结构版本：1=仅基本信息，2=包含加减分规则</summary>
    public int SchemaVersion { get; set; } = 2;

    // ---------------- 配置项 ----------------

    /// <summary>班级名称</summary>
    public string ClassName { get; set; } = "我的班级";

    /// <summary>班主任姓名</summary>
    public string TeacherName { get; set; } = "班主任";

    /// <summary>首次使用向导是否已完成</summary>
    public bool FirstRunDone { get; set; }

    // ---------------- 托盘与悬浮球 ----------------

    /// <summary>点击主界面关闭按钮时藏到托盘继续运行（false = 直接退出程序）</summary>
    public bool CloseToTray { get; set; } = true;

    /// <summary>桌面上是否显示悬浮球</summary>
    public bool FloatingBallVisible { get; set; } = true;

    /// <summary>悬浮球上次停留的位置；为空表示用默认的"屏幕右侧垂直居中"</summary>
    public double? FloatBallLeft { get; set; }

    /// <summary>同上，纵向坐标</summary>
    public double? FloatBallTop { get; set; }

    // ---------------- 自动检查更新 ----------------

    /// <summary>
    /// 更新检查接口地址。留空 = 直接查 GitHub 最新 Release；
    /// 填 Vercel 部署后的地址（如 https://xxx.vercel.app/api/latest）可避开 GitHub API 限流。
    /// </summary>
    public string UpdateApiUrl { get; set; } = "";

    /// <summary>已经弹过"发现新版本"提示的版本号，避免每次启动都打扰</summary>
    public string LastNotifiedUpdate { get; set; } = "";

    /// <summary>加减分预设规则</summary>
    public List<ScoreRule> ScoreRules { get; set; } = new();

    /// <summary>下一条规则的 Id（规则存在配置文件里，需要自己维护自增）</summary>
    public long NextRuleId { get; set; } = 1;

    // ---------------- 内部一次性迁移标记 ----------------

    /// <summary>早期版本内置的默认奖品是否已清理</summary>
    public bool LegacyRewardsCleared { get; set; }

    /// <summary>评分规则分值是否已统一为 +1 / -1</summary>
    public bool RuleDeltaNormalized { get; set; }

    // ---------------- 读写 ----------------

    /// <summary>配置文件完整路径</summary>
    public static string FilePath => Path.Combine(Db.DataFolder, "config.json");

    /// <summary>当前配置（首次访问自动加载）</summary>
    public static AppConfig Current
    {
        get
        {
            if (_current is not null) return _current;
            lock (Gate)
            {
                return _current ??= Load();
            }
        }
    }

    /// <summary>从磁盘加载；文件不存在时尝试迁移旧数据库设置，再写出一份默认配置</summary>
    public static AppConfig Load()
    {
        Directory.CreateDirectory(Db.DataFolder);

        AppConfig config;
        var needSave = false;

        if (File.Exists(FilePath))
        {
            var loaded = TryReadFile();
            if (loaded is null)
            {
                config = new AppConfig();   // 坏文件已备份为 .bad，回到默认值
                needSave = true;
            }
            else
            {
                config = loaded;
            }
        }
        else
        {
            config = MigrateFromDatabase() ?? new AppConfig();
            needSave = true;
        }

        config.Normalize();

        // 规则不在数据库里了：老配置（无规则）或首次运行时，从旧库迁移或使用内置默认
        if (config.ScoreRules.Count == 0)
        {
            config.ScoreRules = MigrateRulesFromDatabase() ?? DefaultRules();
            config.NextRuleId = config.ScoreRules.Count == 0 ? 1 : config.ScoreRules.Max(r => r.Id) + 1;
            config.SchemaVersion = 2;
            needSave = true;
        }

        lock (Gate)
        {
            _current = config;
        }

        if (needSave) Save();
        return config;
    }

    /// <summary>读文件并反序列化；失败返回 null（同时把坏文件另存为 .bad）</summary>
    private static AppConfig? TryReadFile()
    {
        try
        {
            var text = File.ReadAllText(FilePath, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<AppConfig>(text, JsonOptions);
            if (loaded is not null) return loaded;
        }
        catch
        {
            // 落到下面统一处理
        }

        try { File.Copy(FilePath, FilePath + ".bad", overwrite: true); } catch { /* 忽略 */ }
        return null;
    }

    /// <summary>写回磁盘（先写临时文件再替换，避免写一半留下坏文件）</summary>
    public static void Save()
    {
        var config = _current;
        if (config is null) return;

        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Db.DataFolder);
                var json = JsonSerializer.Serialize(config, JsonOptions);
                var temp = FilePath + ".tmp";
                File.WriteAllText(temp, json, Utf8NoBom);

                try
                {
                    if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
                    else File.Move(temp, FilePath);
                }
                catch
                {
                    // 某些文件系统不支持 Replace，退化为直接覆盖
                    File.WriteAllText(FilePath, json, Utf8NoBom);
                    try { File.Delete(temp); } catch { /* 忽略 */ }
                }
            }
            catch
            {
                // 配置保存失败不应该中断正在进行的业务操作
            }
        }
    }

    /// <summary>丢弃内存中的缓存，重新从磁盘读取</summary>
    public static AppConfig Reload()
    {
        lock (Gate)
        {
            _current = null;
            return Current;
        }
    }

    /// <summary>修改配置后立即保存的便捷写法</summary>
    public static void Save(Action<AppConfig> mutate)
    {
        var config = Current;
        mutate(config);
        config.Normalize();
        Save();
    }

    private AppConfig Normalize()
    {
        if (string.IsNullOrWhiteSpace(ClassName)) ClassName = "我的班级";
        else ClassName = ClassName.Trim();

        if (string.IsNullOrWhiteSpace(TeacherName)) TeacherName = "班主任";
        else TeacherName = TeacherName.Trim();

        ScoreRules ??= new List<ScoreRule>();
        UpdateApiUrl = (UpdateApiUrl ?? "").Trim();
        LastNotifiedUpdate = (LastNotifiedUpdate ?? "").Trim();
        if (NextRuleId <= 0)
            NextRuleId = ScoreRules.Count == 0 ? 1 : ScoreRules.Max(r => r.Id) + 1;

        return this;
    }

    /// <summary>内置默认规则：加分项 +1、扣分项 -1</summary>
    public static List<ScoreRule> DefaultRules()
    {
        var seeds = new (string Name, string Category, string Icon)[]
        {
            ("认真听讲", ScoreCategory.Praise, "🎧"),
            ("积极回答", ScoreCategory.Praise, "✋"),
            ("作业优秀", ScoreCategory.Praise, "📘"),
            ("帮助同学", ScoreCategory.Praise, "🤝"),
            ("值日认真", ScoreCategory.Praise, "🧹"),
            ("进步明显", ScoreCategory.Praise, "📈"),
            ("遵守纪律", ScoreCategory.Praise, "✅"),
            ("卫生整洁", ScoreCategory.Praise, "🧼"),
            ("上课说话", ScoreCategory.Improve, "🗣"),
            ("迟到早退", ScoreCategory.Improve, "⏰"),
            ("未交作业", ScoreCategory.Improve, "📕"),
            ("追逐打闹", ScoreCategory.Improve, "⚡"),
            ("桌面凌乱", ScoreCategory.Improve, "🧺"),
            ("不听讲解", ScoreCategory.Improve, "🙉"),
        };

        var list = new List<ScoreRule>(seeds.Length);
        for (var i = 0; i < seeds.Length; i++)
        {
            var (name, category, icon) = seeds[i];
            list.Add(new ScoreRule
            {
                Id = i + 1,
                Name = name,
                Category = category,
                Delta = category == ScoreCategory.Improve ? -1 : 1,
                Icon = icon,
                SortOrder = i,
                IsEnabled = true
            });
        }

        return list;
    }

    /// <summary>从旧版数据库的 ScoreRule 表读取规则；无数据时返回 null</summary>
    private static List<ScoreRule>? MigrateRulesFromDatabase()
    {
        if (!File.Exists(Db.DbPath)) return null;

        try
        {
            using var conn = Db.Open();

            // 老库如果还没做过分值归一化，这里补一次（之后用户自定义的分值不会再被改动）
            var normalized = Db.ScalarLong(conn,
                "SELECT COUNT(1) FROM Setting WHERE Key = 'RuleDeltaNormalized' AND Value = '1'") > 0;

            var list = new List<ScoreRule>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "SELECT Id, Name, Delta, Category, Icon, SortOrder, IsEnabled FROM ScoreRule ORDER BY SortOrder, Id";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var category = reader.IsDBNull(3) ? ScoreCategory.Praise : reader.GetString(3);
                var delta = reader.IsDBNull(2) ? 1 : reader.GetInt32(2);
                if (!normalized) delta = category == ScoreCategory.Improve ? -1 : 1;

                list.Add(new ScoreRule
                {
                    Id = reader.GetInt64(0),
                    Name = reader.GetString(1),
                    Delta = delta,
                    Category = category,
                    Icon = reader.IsDBNull(4) ? "⭐" : reader.GetString(4),
                    SortOrder = reader.IsDBNull(5) ? list.Count : reader.GetInt32(5),
                    IsEnabled = reader.IsDBNull(6) || reader.GetInt32(6) == 1
                });
            }

            return list.Count == 0 ? null : list;
        }
        catch
        {
            // 旧库没有 ScoreRule 表等情况：交给内置默认规则
            return null;
        }
    }

    /// <summary>从旧版数据库的 Setting 表读取一次配置；无旧数据时返回 null</summary>
    private static AppConfig? MigrateFromDatabase()
    {
        if (!File.Exists(Db.DbPath)) return null;

        try
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            using (var conn = Db.Open())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT Key, Value FROM Setting";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (reader.IsDBNull(0)) continue;
                    map[reader.GetString(0)] = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                }
            }

            if (map.Count == 0) return null;

            var config = new AppConfig
            {
                FirstRunDone = Truthy(map, "FirstRunDone"),
                LegacyRewardsCleared = Truthy(map, "LegacyRewardsCleared"),
                RuleDeltaNormalized = Truthy(map, "RuleDeltaNormalized")
            };

            if (map.TryGetValue("ClassName", out var className) && !string.IsNullOrWhiteSpace(className))
                config.ClassName = className;
            if (map.TryGetValue("TeacherName", out var teacher) && !string.IsNullOrWhiteSpace(teacher))
                config.TeacherName = teacher;

            return config;
        }
        catch
        {
            // 旧库不存在 Setting 表等异常：按全新配置处理
            return null;
        }
    }

    private static bool Truthy(IReadOnlyDictionary<string, string> map, string key)
        => map.TryGetValue(key, out var v) && (v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase));
}

using System.IO;
using ClassManagementAssistant.Services;
using Microsoft.Data.Sqlite;

namespace ClassManagementAssistant.Data;

/// <summary>
/// 本地 SQLite 数据库（纯离线）。数据文件位于 %AppData%\ClassManagementAssistant\classdata.db
/// </summary>
public static class Db
{
    public const string DateFormat = "yyyy-MM-dd HH:mm:ss";

    /// <summary>数据目录：默认 %AppData%\ClassManagementAssistant，可用环境变量 CMA_DATA_DIR 覆盖（便于多套数据/测试）</summary>
    public static string DataFolder { get; } =
        Environment.GetEnvironmentVariable("CMA_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "ClassManagementAssistant");

    public static string DbPath { get; } = Path.Combine(DataFolder, "classdata.db");

    public static string ConnectionString { get; } = new SqliteConnectionStringBuilder
    {
        DataSource = DbPath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Shared
    }.ToString();

    public static SqliteConnection Open()
    {
        var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    public static void Initialize()
    {
        Directory.CreateDirectory(DataFolder);

        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS Student(
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    StudentNo   TEXT    NOT NULL DEFAULT '',
    Name        TEXT    NOT NULL,
    Gender      TEXT    NOT NULL DEFAULT '男',
    GroupName   TEXT    NOT NULL DEFAULT '',
    AvatarSeed  INTEGER NOT NULL DEFAULT 0,
    TotalScore  INTEGER NOT NULL DEFAULT 0,
    CreatedAt   TEXT    NOT NULL,
    IsArchived  INTEGER NOT NULL DEFAULT 0
);

-- 旧版本的加减分规则表：新版本规则存 config.json，保留建表只为兼容老库（仅在迁移时读一次）
CREATE TABLE IF NOT EXISTS ScoreRule(
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    Name        TEXT    NOT NULL,
    Delta       INTEGER NOT NULL,
    Category    TEXT    NOT NULL,
    Icon        TEXT    NOT NULL DEFAULT '⭐',
    SortOrder   INTEGER NOT NULL DEFAULT 0,
    IsEnabled   INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS ScoreRecord(
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    StudentId   INTEGER NOT NULL,
    RuleId      INTEGER NULL,
    RuleName    TEXT    NOT NULL DEFAULT '',
    Category    TEXT    NOT NULL,
    Delta       INTEGER NOT NULL,
    Remark      TEXT    NOT NULL DEFAULT '',
    CreatedAt   TEXT    NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_ScoreRecord_Student ON ScoreRecord(StudentId);
CREATE INDEX IF NOT EXISTS IX_ScoreRecord_Time ON ScoreRecord(CreatedAt);

CREATE TABLE IF NOT EXISTS Reward(
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    Name        TEXT    NOT NULL,
    Cost        INTEGER NOT NULL,
    Stock       INTEGER NOT NULL DEFAULT -1,
    Icon        TEXT    NOT NULL DEFAULT '🎁',
    Description TEXT    NOT NULL DEFAULT '',
    IsActive    INTEGER NOT NULL DEFAULT 1
);

CREATE TABLE IF NOT EXISTS RedeemRecord(
    Id          INTEGER PRIMARY KEY AUTOINCREMENT,
    StudentId   INTEGER NOT NULL,
    RewardId    INTEGER NOT NULL,
    RewardName  TEXT    NOT NULL DEFAULT '',
    Cost        INTEGER NOT NULL,
    CreatedAt   TEXT    NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_RedeemRecord_Student ON RedeemRecord(StudentId);

-- 旧版本的配置表：新版本配置全部改存 config.json。
-- 保留建表语句只为兼容老库，代码仅在首次迁移时读取一次，之后不再写入。
CREATE TABLE IF NOT EXISTS Setting(
    Key   TEXT PRIMARY KEY,
    Value TEXT NOT NULL DEFAULT ''
);
";
        cmd.ExecuteNonQuery();

        SeedIfEmpty(conn);
    }

    private static void SeedIfEmpty(SqliteConnection conn)
    {
        // 加减分规则已改为保存在 config.json（见 AppConfig.DefaultRules），数据库不再预置

        // 奖品不预置：由老师按班级情况自行添加
        ClearLegacyRewards(conn);
    }

    /// <summary>
    /// 一次性清理早期版本内置的默认奖品（未产生兑换记录的才删）。
    /// 之后的版本不再预置任何奖品。
    /// </summary>
    private static void ClearLegacyRewards(SqliteConnection conn)
    {
        if (AppConfig.Current.LegacyRewardsCleared) return;

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = @"
DELETE FROM Reward
WHERE Name IN ('小零食','图书优先借阅','免写作业券','精美文具','自选座位','班级小助手','与老师共进午餐','荣誉奖状')
  AND NOT EXISTS (SELECT 1 FROM RedeemRecord r WHERE r.RewardId = Reward.Id);";
            cmd.ExecuteNonQuery();
        }

        AppConfig.Save(c => c.LegacyRewardsCleared = true);
    }

    public static long ScalarLong(SqliteConnection conn, string sql, params (string, object?)[] args)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
        var result = cmd.ExecuteScalar();
        return result is null or DBNull ? 0 : Convert.ToInt64(result);
    }

    public static string Now => DateTime.Now.ToString(DateFormat);

    public static string Format(DateTime dt) => dt.ToString(DateFormat);
}

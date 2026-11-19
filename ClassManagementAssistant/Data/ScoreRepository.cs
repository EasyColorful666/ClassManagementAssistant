using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;
using Microsoft.Data.Sqlite;

namespace ClassManagementAssistant.Data;

public static class ScoreRepository
{
    // ---------------- 规则 ----------------

    /// <summary>读取加减分规则（存在 config.json 里，不在数据库）</summary>
    public static List<ScoreRule> GetRules(bool includeDisabled = false)
    {
        var all = AppConfig.Current.ScoreRules;
        var query = includeDisabled ? all : all.Where(r => r.IsEnabled);

        // 返回副本：调用方（编辑器）可能先改对象再保存，不能污染内存中的配置
        return query
            .OrderBy(r => r.SortOrder)
            .ThenBy(r => r.Id)
            .Select(Clone)
            .ToList();
    }

    public static long AddRule(ScoreRule r)
    {
        var cfg = AppConfig.Current;

        var id = cfg.ScoreRules.Count == 0 ? 1 : Math.Max(cfg.NextRuleId, cfg.ScoreRules.Max(x => x.Id) + 1);
        r.Id = id;
        r.SortOrder = cfg.ScoreRules.Count == 0 ? 0 : cfg.ScoreRules.Max(x => x.SortOrder) + 1;
        r.IsEnabled = true;

        cfg.ScoreRules.Add(Clone(r));
        cfg.NextRuleId = id + 1;
        AppConfig.Save();

        return id;
    }

    public static void UpdateRule(ScoreRule r)
    {
        var cfg = AppConfig.Current;
        var target = cfg.ScoreRules.FirstOrDefault(x => x.Id == r.Id);
        if (target is null) return;

        target.Name = r.Name;
        target.Delta = r.Delta;
        target.Category = r.Category;
        target.Icon = r.Icon;
        target.IsEnabled = r.IsEnabled;

        AppConfig.Save();
    }

    public static void DeleteRule(long id)
    {
        if (AppConfig.Current.ScoreRules.RemoveAll(x => x.Id == id) > 0)
            AppConfig.Save();
    }

    private static ScoreRule Clone(ScoreRule r) => new()
    {
        Id = r.Id,
        Name = r.Name,
        Delta = r.Delta,
        Category = r.Category,
        Icon = r.Icon,
        SortOrder = r.SortOrder,
        IsEnabled = r.IsEnabled
    };

    // ---------------- 加减分 ----------------

    /// <summary>
    /// 对多个学生应用同一条加减分，返回新增的流水 Id（用于撤销）。总分与流水在同一事务内更新。
    /// </summary>
    public static List<long> Apply(IReadOnlyCollection<long> studentIds, long? ruleId, string ruleName,
        string category, int delta, string remark = "")
    {
        var ids = new List<long>();
        if (studentIds.Count == 0) return ids;

        using var conn = Db.Open();
        using var tx = conn.BeginTransaction();
        var now = Db.Now;

        foreach (var sid in studentIds)
        {
            using (var insert = conn.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText = @"
INSERT INTO ScoreRecord(StudentId, RuleId, RuleName, Category, Delta, Remark, CreatedAt)
VALUES(@sid,@rid,@rn,@cat,@delta,@remark,@time);
SELECT last_insert_rowid();";
                insert.Parameters.AddWithValue("@sid", sid);
                insert.Parameters.AddWithValue("@rid", (object?)ruleId ?? DBNull.Value);
                insert.Parameters.AddWithValue("@rn", ruleName);
                insert.Parameters.AddWithValue("@cat", category);
                insert.Parameters.AddWithValue("@delta", delta);
                insert.Parameters.AddWithValue("@remark", remark);
                insert.Parameters.AddWithValue("@time", now);
                ids.Add(Convert.ToInt64(insert.ExecuteScalar()));
            }

            using (var update = conn.CreateCommand())
            {
                update.Transaction = tx;
                update.CommandText = "UPDATE Student SET TotalScore = TotalScore + @delta WHERE Id = @sid";
                update.Parameters.AddWithValue("@delta", delta);
                update.Parameters.AddWithValue("@sid", sid);
                update.ExecuteNonQuery();
            }
        }

        tx.Commit();
        return ids;
    }

    public static List<ScoreRecord> GetRecords(DateTime? from = null, DateTime? to = null,
        long? studentId = null, string? category = null, int limit = 1000)
    {
        var list = new List<ScoreRecord>();
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();

        var where = new List<string>();
        if (from.HasValue) where.Add("r.CreatedAt >= @from");
        if (to.HasValue) where.Add("r.CreatedAt <= @to");
        if (studentId.HasValue) where.Add("r.StudentId = @sid");
        if (!string.IsNullOrEmpty(category)) where.Add("r.Category = @cat");

        cmd.CommandText = @"
SELECT r.*, IFNULL(s.Name,'(已删除)') AS SName, IFNULL(s.StudentNo,'') AS SNo
FROM ScoreRecord r LEFT JOIN Student s ON s.Id = r.StudentId" +
                          (where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "") +
                          " ORDER BY r.CreatedAt DESC, r.Id DESC LIMIT @limit";

        if (from.HasValue) cmd.Parameters.AddWithValue("@from", Db.Format(from.Value));
        if (to.HasValue) cmd.Parameters.AddWithValue("@to", Db.Format(to.Value));
        if (studentId.HasValue) cmd.Parameters.AddWithValue("@sid", studentId.Value);
        if (!string.IsNullOrEmpty(category)) cmd.Parameters.AddWithValue("@cat", category);
        cmd.Parameters.AddWithValue("@limit", limit);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ScoreRecord
            {
                Id = reader.GetInt64(reader.GetOrdinal("Id")),
                StudentId = reader.GetInt64(reader.GetOrdinal("StudentId")),
                StudentName = reader.GetString(reader.GetOrdinal("SName")),
                StudentNo = reader.GetString(reader.GetOrdinal("SNo")),
                RuleId = reader.IsDBNull(reader.GetOrdinal("RuleId")) ? null : reader.GetInt64(reader.GetOrdinal("RuleId")),
                RuleName = reader.GetString(reader.GetOrdinal("RuleName")),
                Category = reader.GetString(reader.GetOrdinal("Category")),
                Delta = reader.GetInt32(reader.GetOrdinal("Delta")),
                Remark = reader.GetString(reader.GetOrdinal("Remark")),
                CreatedAt = StudentRepository.ParseDate(reader.GetString(reader.GetOrdinal("CreatedAt")))
            });
        }
        return list;
    }

    /// <summary>撤销一条流水，并把分数回滚</summary>
    public static bool Revoke(long recordId)
    {
        using var conn = Db.Open();
        using var tx = conn.BeginTransaction();

        long studentId;
        int delta;
        using (var select = conn.CreateCommand())
        {
            select.Transaction = tx;
            select.CommandText = "SELECT StudentId, Delta FROM ScoreRecord WHERE Id=@id";
            select.Parameters.AddWithValue("@id", recordId);
            using var reader = select.ExecuteReader();
            if (!reader.Read()) return false;
            studentId = reader.GetInt64(0);
            delta = reader.GetInt32(1);
        }

        using (var del = conn.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM ScoreRecord WHERE Id=@id";
            del.Parameters.AddWithValue("@id", recordId);
            del.ExecuteNonQuery();
        }

        using (var upd = conn.CreateCommand())
        {
            upd.Transaction = tx;
            upd.CommandText = "UPDATE Student SET TotalScore = TotalScore - @delta WHERE Id=@sid";
            upd.Parameters.AddWithValue("@delta", delta);
            upd.Parameters.AddWithValue("@sid", studentId);
            upd.ExecuteNonQuery();
        }

        tx.Commit();
        return true;
    }

    /// <summary>统计每个学生的表扬 / 待改进次数</summary>
    public static Dictionary<long, (int Praise, int Improve)> GetStats()
    {
        var dict = new Dictionary<long, (int, int)>();
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT StudentId,
       SUM(CASE WHEN Category = '表扬' THEN 1 ELSE 0 END) AS P,
       SUM(CASE WHEN Category = '待改进' THEN 1 ELSE 0 END) AS I
FROM ScoreRecord GROUP BY StudentId";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            dict[reader.GetInt64(0)] = (reader.GetInt32(1), reader.GetInt32(2));
        }
        return dict;
    }

    /// <summary>统计每个学生的加分合计 / 减分合计（减分返回正数便于展示）</summary>
    public static Dictionary<long, (int Plus, int Minus)> GetPointStats()
    {
        var dict = new Dictionary<long, (int, int)>();
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT StudentId,
       SUM(CASE WHEN Category = '表扬' AND Delta > 0 THEN Delta ELSE 0 END) AS Plus,
       SUM(CASE WHEN Category = '待改进' AND Delta < 0 THEN -Delta ELSE 0 END) AS Minus
FROM ScoreRecord GROUP BY StudentId";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            dict[reader.GetInt64(0)] = (reader.GetInt32(1), reader.GetInt32(2));
        }
        return dict;
    }

    /// <summary>指定时间段内每个学生的净得分</summary>
    public static Dictionary<long, int> GetPeriodScores(DateTime from, DateTime to)
    {
        var dict = new Dictionary<long, int>();
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT StudentId, SUM(Delta) FROM ScoreRecord
WHERE CreatedAt >= @from AND CreatedAt <= @to
GROUP BY StudentId";
        cmd.Parameters.AddWithValue("@from", Db.Format(from));
        cmd.Parameters.AddWithValue("@to", Db.Format(to));
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) dict[reader.GetInt64(0)] = reader.GetInt32(1);
        return dict;
    }

    public static int CountRecords()
    {
        using var conn = Db.Open();
        return (int)Db.ScalarLong(conn, "SELECT COUNT(1) FROM ScoreRecord");
    }
}

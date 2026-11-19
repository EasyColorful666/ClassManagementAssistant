using ClassManagementAssistant.Models;

namespace ClassManagementAssistant.Data;

public static class RewardRepository
{
    public static List<Reward> GetAll(bool includeInactive = false)
    {
        var list = new List<Reward>();
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Reward" + (includeInactive ? "" : " WHERE IsActive = 1") +
                          " ORDER BY Cost ASC, Id ASC";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new Reward
            {
                Id = reader.GetInt64(reader.GetOrdinal("Id")),
                Name = reader.GetString(reader.GetOrdinal("Name")),
                Cost = reader.GetInt32(reader.GetOrdinal("Cost")),
                Stock = reader.GetInt32(reader.GetOrdinal("Stock")),
                Icon = reader.GetString(reader.GetOrdinal("Icon")),
                Description = reader.GetString(reader.GetOrdinal("Description")),
                IsActive = reader.GetInt32(reader.GetOrdinal("IsActive")) == 1
            });
        }
        return list;
    }

    public static long Add(Reward r)
    {
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
INSERT INTO Reward(Name, Cost, Stock, Icon, Description, IsActive)
VALUES(@n,@c,@s,@i,@d,@a);
SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("@n", r.Name);
        cmd.Parameters.AddWithValue("@c", r.Cost);
        cmd.Parameters.AddWithValue("@s", r.Stock);
        cmd.Parameters.AddWithValue("@i", r.Icon);
        cmd.Parameters.AddWithValue("@d", r.Description);
        cmd.Parameters.AddWithValue("@a", r.IsActive ? 1 : 0);
        return Convert.ToInt64(cmd.ExecuteScalar());
    }

    public static void Update(Reward r)
    {
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "UPDATE Reward SET Name=@n, Cost=@c, Stock=@s, Icon=@i, Description=@d, IsActive=@a WHERE Id=@id";
        cmd.Parameters.AddWithValue("@n", r.Name);
        cmd.Parameters.AddWithValue("@c", r.Cost);
        cmd.Parameters.AddWithValue("@s", r.Stock);
        cmd.Parameters.AddWithValue("@i", r.Icon);
        cmd.Parameters.AddWithValue("@d", r.Description);
        cmd.Parameters.AddWithValue("@a", r.IsActive ? 1 : 0);
        cmd.Parameters.AddWithValue("@id", r.Id);
        cmd.ExecuteNonQuery();
    }

    public static void Delete(long id)
    {
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Reward WHERE Id=@id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// 兑换奖品：校验积分与库存 → 扣分（写入流水）→ 扣库存 → 写兑换记录，全在同一事务内。
    /// </summary>
    public static (bool Ok, string Message) Redeem(long studentId, Reward reward)
    {
        using var conn = Db.Open();
        using var tx = conn.BeginTransaction();

        string studentName;
        int totalScore;
        using (var q = conn.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "SELECT Name, TotalScore FROM Student WHERE Id=@id";
            q.Parameters.AddWithValue("@id", studentId);
            using var reader = q.ExecuteReader();
            if (!reader.Read()) return (false, "学生不存在");
            studentName = reader.GetString(0);
            totalScore = reader.GetInt32(1);
        }

        if (totalScore < reward.Cost)
            return (false, $"{studentName} 当前 {totalScore} 分，不足以兑换「{reward.Name}」（需 {reward.Cost} 分）");

        int stock;
        using (var q = conn.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "SELECT Stock FROM Reward WHERE Id=@id";
            q.Parameters.AddWithValue("@id", reward.Id);
            var v = q.ExecuteScalar();
            if (v is null or DBNull) return (false, "奖品不存在");
            stock = Convert.ToInt32(v);
        }
        if (stock == 0) return (false, $"「{reward.Name}」已兑完，请补货");

        var now = Db.Now;

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
INSERT INTO RedeemRecord(StudentId, RewardId, RewardName, Cost, CreatedAt)
VALUES(@sid,@rid,@rn,@cost,@time)";
            cmd.Parameters.AddWithValue("@sid", studentId);
            cmd.Parameters.AddWithValue("@rid", reward.Id);
            cmd.Parameters.AddWithValue("@rn", reward.Name);
            cmd.Parameters.AddWithValue("@cost", reward.Cost);
            cmd.Parameters.AddWithValue("@time", now);
            cmd.ExecuteNonQuery();
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
INSERT INTO ScoreRecord(StudentId, RuleId, RuleName, Category, Delta, Remark, CreatedAt)
VALUES(@sid, NULL, @rn, '兑换', @delta, @remark, @time)";
            cmd.Parameters.AddWithValue("@sid", studentId);
            cmd.Parameters.AddWithValue("@rn", "兑换：" + reward.Name);
            cmd.Parameters.AddWithValue("@delta", -reward.Cost);
            cmd.Parameters.AddWithValue("@remark", $"兑换奖品「{reward.Name}」");
            cmd.Parameters.AddWithValue("@time", now);
            cmd.ExecuteNonQuery();
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Student SET TotalScore = TotalScore - @cost WHERE Id=@sid";
            cmd.Parameters.AddWithValue("@cost", reward.Cost);
            cmd.Parameters.AddWithValue("@sid", studentId);
            cmd.ExecuteNonQuery();
        }

        if (stock > 0)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Reward SET Stock = Stock - 1 WHERE Id=@id";
            cmd.Parameters.AddWithValue("@id", reward.Id);
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
        return (true, $"{studentName} 成功兑换「{reward.Name}」，扣除 {reward.Cost} 分");
    }

    public static List<RedeemRecord> GetRecords(long? studentId = null, int limit = 500)
    {
        var list = new List<RedeemRecord>();
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT r.*, IFNULL(s.Name,'(已删除)') AS SName
FROM RedeemRecord r LEFT JOIN Student s ON s.Id = r.StudentId" +
                          (studentId.HasValue ? " WHERE r.StudentId = @sid" : "") +
                          " ORDER BY r.CreatedAt DESC, r.Id DESC LIMIT @limit";
        if (studentId.HasValue) cmd.Parameters.AddWithValue("@sid", studentId.Value);
        cmd.Parameters.AddWithValue("@limit", limit);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new RedeemRecord
            {
                Id = reader.GetInt64(reader.GetOrdinal("Id")),
                StudentId = reader.GetInt64(reader.GetOrdinal("StudentId")),
                StudentName = reader.GetString(reader.GetOrdinal("SName")),
                RewardId = reader.GetInt64(reader.GetOrdinal("RewardId")),
                RewardName = reader.GetString(reader.GetOrdinal("RewardName")),
                Cost = reader.GetInt32(reader.GetOrdinal("Cost")),
                CreatedAt = StudentRepository.ParseDate(reader.GetString(reader.GetOrdinal("CreatedAt")))
            });
        }
        return list;
    }

    public static int RedeemCount()
    {
        using var conn = Db.Open();
        return (int)Db.ScalarLong(conn, "SELECT COUNT(1) FROM RedeemRecord");
    }
}

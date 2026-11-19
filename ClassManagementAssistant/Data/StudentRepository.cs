using ClassManagementAssistant.Models;
using Microsoft.Data.Sqlite;

namespace ClassManagementAssistant.Data;

public static class StudentRepository
{
    public static List<Student> GetAll(bool includeArchived = false, string? keyword = null, string? group = null)
    {
        var list = new List<Student>();
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        var where = new List<string>();
        if (!includeArchived) where.Add("IsArchived = 0");
        if (!string.IsNullOrWhiteSpace(keyword)) where.Add("(Name LIKE @kw OR StudentNo LIKE @kw)");
        if (!string.IsNullOrWhiteSpace(group)) where.Add("GroupName = @g");

        cmd.CommandText = "SELECT * FROM Student" +
                          (where.Count > 0 ? " WHERE " + string.Join(" AND ", where) : "") +
                          " ORDER BY TotalScore DESC, Id ASC";
        if (!string.IsNullOrWhiteSpace(keyword)) cmd.Parameters.AddWithValue("@kw", $"%{keyword.Trim()}%");
        if (!string.IsNullOrWhiteSpace(group)) cmd.Parameters.AddWithValue("@g", group);

        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add(Map(reader));
        return list;
    }

    public static Student? GetById(long id)
    {
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Student WHERE Id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    /// <summary>新增学生；若带预设积分，同一事务内生成初始加分/扣分记录</summary>
    public static long Add(Student s)
    {
        using var conn = Db.Open();
        using var tx = conn.BeginTransaction();

        long id;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = @"
INSERT INTO Student(StudentNo, Name, Gender, GroupName, AvatarSeed, TotalScore, CreatedAt, IsArchived)
VALUES(@no,@name,@gender,@group,@seed,0,@created,0);
SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("@no", s.StudentNo);
            cmd.Parameters.AddWithValue("@name", s.Name);
            cmd.Parameters.AddWithValue("@gender", s.Gender);
            cmd.Parameters.AddWithValue("@group", s.GroupName);
            cmd.Parameters.AddWithValue("@seed", s.AvatarSeed);
            cmd.Parameters.AddWithValue("@created", Db.Format(s.CreatedAt));
            id = Convert.ToInt64(cmd.ExecuteScalar());
        }

        ApplyInitialScore(conn, tx, id, s.InitPlus, s.InitMinus);
        tx.Commit();
        return id;
    }

    public static void AddRange(IEnumerable<Student> students)
    {
        using var conn = Db.Open();
        using var tx = conn.BeginTransaction();

        foreach (var s in students)
        {
            long id;
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO Student(StudentNo, Name, Gender, GroupName, AvatarSeed, TotalScore, CreatedAt, IsArchived)
VALUES(@no,@name,@gender,@group,@seed,0,@created,0);
SELECT last_insert_rowid();";
                cmd.Parameters.AddWithValue("@no", s.StudentNo);
                cmd.Parameters.AddWithValue("@name", s.Name);
                cmd.Parameters.AddWithValue("@gender", s.Gender);
                cmd.Parameters.AddWithValue("@group", s.GroupName);
                cmd.Parameters.AddWithValue("@seed", s.AvatarSeed);
                cmd.Parameters.AddWithValue("@created", Db.Format(DateTime.Now));
                id = Convert.ToInt64(cmd.ExecuteScalar());
            }

            ApplyInitialScore(conn, tx, id, s.InitPlus, s.InitMinus);
        }

        tx.Commit();
    }

    /// <summary>
    /// 把预设的加分/扣分写成两条流水，并同步 TotalScore。
    /// 这样卡片分数条、光荣榜、报表、按流水重算都能直接复用，不需要额外的"初始分"字段。
    /// </summary>
    private static void ApplyInitialScore(SqliteConnection conn, SqliteTransaction tx,
        long studentId, int plus, int minus, string remark = "导入时预设的原有积分")
    {
        if (plus <= 0 && minus <= 0) return;

        var now = Db.Now;

        if (plus > 0)
            InsertInitRecord(conn, tx, studentId, "初始加分", ScoreCategory.Praise, plus, remark, now);

        if (minus > 0)
            InsertInitRecord(conn, tx, studentId, "初始扣分", ScoreCategory.Improve, -minus, remark, now);

        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE Student SET TotalScore = @t WHERE Id = @id";
        cmd.Parameters.AddWithValue("@t", plus - minus);
        cmd.Parameters.AddWithValue("@id", studentId);
        cmd.ExecuteNonQuery();
    }

    private static void InsertInitRecord(SqliteConnection conn, SqliteTransaction tx, long studentId,
        string ruleName, string category, int delta, string remark, string now)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = @"
INSERT INTO ScoreRecord(StudentId, RuleId, RuleName, Category, Delta, Remark, CreatedAt)
VALUES(@sid, NULL, @rn, @cat, @delta, @remark, @time)";
        cmd.Parameters.AddWithValue("@sid", studentId);
        cmd.Parameters.AddWithValue("@rn", ruleName);
        cmd.Parameters.AddWithValue("@cat", category);
        cmd.Parameters.AddWithValue("@delta", delta);
        cmd.Parameters.AddWithValue("@remark", remark);
        cmd.Parameters.AddWithValue("@time", now);
        cmd.ExecuteNonQuery();
    }

    public static void Update(Student s)
    {
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
UPDATE Student SET StudentNo=@no, Name=@name, Gender=@gender, GroupName=@group, AvatarSeed=@seed WHERE Id=@id";
        cmd.Parameters.AddWithValue("@no", s.StudentNo);
        cmd.Parameters.AddWithValue("@name", s.Name);
        cmd.Parameters.AddWithValue("@gender", s.Gender);
        cmd.Parameters.AddWithValue("@group", s.GroupName);
        cmd.Parameters.AddWithValue("@seed", s.AvatarSeed);
        cmd.Parameters.AddWithValue("@id", s.Id);
        cmd.ExecuteNonQuery();
    }

    public static void Delete(long id)
    {
        using var conn = Db.Open();
        using var tx = conn.BeginTransaction();

        using (var c1 = conn.CreateCommand())
        {
            c1.Transaction = tx;
            c1.CommandText = "DELETE FROM ScoreRecord WHERE StudentId = @id";
            c1.Parameters.AddWithValue("@id", id);
            c1.ExecuteNonQuery();
        }
        using (var c2 = conn.CreateCommand())
        {
            c2.Transaction = tx;
            c2.CommandText = "DELETE FROM RedeemRecord WHERE StudentId = @id";
            c2.Parameters.AddWithValue("@id", id);
            c2.ExecuteNonQuery();
        }
        using (var c3 = conn.CreateCommand())
        {
            c3.Transaction = tx;
            c3.CommandText = "DELETE FROM Student WHERE Id = @id";
            c3.Parameters.AddWithValue("@id", id);
            c3.ExecuteNonQuery();
        }

        tx.Commit();
    }

    public static void SetArchived(long id, bool archived)
    {
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Student SET IsArchived = @a WHERE Id = @id";
        cmd.Parameters.AddWithValue("@a", archived ? 1 : 0);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>按流水重算所有学生总分（对账用）</summary>
    public static void RecalculateTotals()
    {
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
UPDATE Student SET TotalScore = IFNULL(
    (SELECT SUM(Delta) FROM ScoreRecord WHERE ScoreRecord.StudentId = Student.Id), 0)";
        cmd.ExecuteNonQuery();
    }

    public static List<string> GetGroups()
    {
        var list = new List<string>();
        using var conn = Db.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT DISTINCT GroupName FROM Student WHERE GroupName <> '' AND IsArchived = 0 ORDER BY GroupName";
        using var reader = cmd.ExecuteReader();
        while (reader.Read()) list.Add(reader.GetString(0));
        return list;
    }

    public static int Count()
    {
        using var conn = Db.Open();
        return (int)Db.ScalarLong(conn, "SELECT COUNT(1) FROM Student WHERE IsArchived = 0");
    }

    internal static Student Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt64(r.GetOrdinal("Id")),
        StudentNo = r.GetString(r.GetOrdinal("StudentNo")),
        Name = r.GetString(r.GetOrdinal("Name")),
        Gender = r.GetString(r.GetOrdinal("Gender")),
        GroupName = r.GetString(r.GetOrdinal("GroupName")),
        AvatarSeed = r.GetInt32(r.GetOrdinal("AvatarSeed")),
        TotalScore = r.GetInt32(r.GetOrdinal("TotalScore")),
        CreatedAt = ParseDate(r.GetString(r.GetOrdinal("CreatedAt"))),
        IsArchived = r.GetInt32(r.GetOrdinal("IsArchived")) == 1
    };

    internal static DateTime ParseDate(string text) =>
        DateTime.TryParse(text, out var dt) ? dt : DateTime.MinValue;
}

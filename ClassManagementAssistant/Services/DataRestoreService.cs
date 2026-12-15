using System.IO;
using System.IO.Compression;
using System.Text.Json;
using ClassManagementAssistant.Data;
using Microsoft.Data.Sqlite;

namespace ClassManagementAssistant.Services;

/// <summary>导入前的考察结果：告诉用户这个文件里到底是什么数据</summary>
public sealed record DataPackageInfo(
    string SourcePath, bool IsPackage, string ClassName, int StudentCount, int RecordCount,
    DateTime? ExportedAt, bool HasConfig)
{
    public string KindText => IsPackage ? "数据备份包" : "数据库文件";
}

/// <summary>一次导入的结果</summary>
public sealed record DataRestoreResult(
    string SourcePath, string BackupPath, string ClassName, int StudentCount, int RecordCount);

/// <summary>
/// 数据文件导入：把导出过的 zip 备份包（或直接一个 classdata.db）恢复回来。
/// 导入前会先把当前数据导出成一份 zip 放到 backups 目录，误点也还能退回去。
/// </summary>
public static class DataRestoreService
{
    /// <summary>数据目录下存放"导入前备份"的子目录</summary>
    public static string BackupFolder => Path.Combine(Db.DataFolder, "backups");

    /// <summary>只考察不落盘：确认是能用的数据文件，顺带报出里面的规模</summary>
    public static DataPackageInfo Inspect(string sourcePath)
    {
        using var staged = Stage(sourcePath);
        var (students, records) = Validate(staged.DbPath);
        var className = ReadClassName(staged.ConfigPath);

        DateTime? exportedAt = null;
        try { exportedAt = File.GetLastWriteTime(sourcePath); }
        catch { /* 拿不到时间不影响导入 */ }

        return new DataPackageInfo(
            sourcePath,
            IsPackage(sourcePath),
            string.IsNullOrWhiteSpace(className) ? "未知班级" : className,
            students,
            records,
            exportedAt,
            staged.ConfigPath is not null);
    }

    /// <summary>真正执行导入：先备份现有数据，再替换数据库与配置文件</summary>
    public static DataRestoreResult Restore(string sourcePath)
    {
        using var staged = Stage(sourcePath);
        var (students, records) = Validate(staged.DbPath);
        var className = ReadClassName(staged.ConfigPath);

        // 1) 兜底备份：万一导入的不是想要的那份，还能从 backups 里找回来
        Directory.CreateDirectory(BackupFolder);
        var backupPath = Path.Combine(BackupFolder, $"恢复前备份_{DateTime.Now:yyyyMMdd_HHmmss}.zip");
        DataExportService.Export(backupPath, AppConfig.Current.ClassName);

        // 2) 关掉连接池：池子握着文件句柄时替换数据库会报"正被另一进程使用"
        SqliteConnection.ClearAllPools();

        // 3) WAL 边车文件留着的话会盖过新库，必须先删
        foreach (var sidecar in new[] { "-wal", "-shm" })
        {
            var path = Db.DbPath + sidecar;
            if (File.Exists(path)) File.Delete(path);
        }

        File.Copy(staged.DbPath, Db.DbPath, overwrite: true);

        // 4) 配置一起恢复（班级名称、规则、界面设置），否则会出现"数据是新班级、名字还是旧的"
        if (staged.ConfigPath is not null)
            File.Copy(staged.ConfigPath, AppConfig.FilePath, overwrite: true);

        return new DataRestoreResult(sourcePath, backupPath,
            string.IsNullOrWhiteSpace(className) ? "未知班级" : className, students, records);
    }

    public static bool IsPackage(string path)
        => string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);

    // ---------------- 内部实现 ----------------

    /// <summary>把数据文件解到临时目录，交给后面的校验与替换；临时目录用完即删</summary>
    private static StagedData Stage(string sourcePath)
    {
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("找不到这个文件。", sourcePath);

        var root = Path.Combine(Path.GetTempPath(), "cma-restore-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        var dbPath = Path.Combine(root, DataExportService.DbEntry);
        string? configPath = null;

        try
        {
            if (IsPackage(sourcePath))
            {
                using var archive = ZipFile.OpenRead(sourcePath);

                var dbEntry = archive.Entries.FirstOrDefault(e =>
                                  e.Name.Equals(DataExportService.DbEntry, StringComparison.OrdinalIgnoreCase))
                              ?? archive.Entries.FirstOrDefault(e =>
                                  e.Name.EndsWith(".db", StringComparison.OrdinalIgnoreCase));

                if (dbEntry is null)
                    throw new InvalidDataException("压缩包里没有找到数据库文件（classdata.db）。");

                dbEntry.ExtractToFile(dbPath, overwrite: true);

                var configEntry = archive.Entries.FirstOrDefault(e =>
                    e.Name.Equals(DataExportService.ConfigEntry, StringComparison.OrdinalIgnoreCase));

                if (configEntry is not null)
                {
                    configPath = Path.Combine(root, DataExportService.ConfigEntry);
                    configEntry.ExtractToFile(configPath, overwrite: true);
                }
            }
            else
            {
                File.Copy(sourcePath, dbPath, overwrite: true);

                // 手工拷贝的场景：db 旁边放着 config.json 就一起带上
                var sibling = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sourcePath))!,
                    DataExportService.ConfigEntry);
                if (File.Exists(sibling))
                {
                    configPath = Path.Combine(root, DataExportService.ConfigEntry);
                    File.Copy(sibling, configPath, overwrite: true);
                }
            }

            return new StagedData(root, dbPath, configPath);
        }
        catch
        {
            TryDelete(root);
            throw;
        }
    }

    /// <summary>校验数据库并数出规模；不是本软件的数据文件会抛 InvalidDataException</summary>
    private static (int Students, int Records) Validate(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false    // 池子会握着句柄，后面替换文件就删不掉了
        };

        int students, records;
        using (var conn = new SqliteConnection(builder.ToString()))
        {
            conn.Open();

            var check = ScalarText(conn, "PRAGMA integrity_check");
            if (!string.Equals(check, "ok", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"数据库自检没通过（{check}），文件可能已损坏。");

            var hasStudentTable = ScalarLong(conn,
                "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = 'Student'");
            if (hasStudentTable == 0)
                throw new InvalidDataException("这个文件里没有学生表，不像是本软件导出的数据。");

            students = (int)ScalarLong(conn, "SELECT COUNT(1) FROM Student");

            // 老库可能还没有 ScoreRecord 表，缺表就当 0 条
            var hasRecordTable = ScalarLong(conn,
                "SELECT COUNT(1) FROM sqlite_master WHERE type = 'table' AND name = 'ScoreRecord'") > 0;
            records = hasRecordTable ? (int)ScalarLong(conn, "SELECT COUNT(1) FROM ScoreRecord") : 0;
        }

        // 打开 WAL 库会顺手生成 -wal / -shm，别让它们跟着新库一起被复制过去
        foreach (var sidecar in new[] { "-wal", "-shm" })
        {
            var path = dbPath + sidecar;
            if (File.Exists(path)) File.Delete(path);
        }

        return (students, records);
    }

    /// <summary>从包里的 config.json 读班级名（读不到就算了，不影响导入）</summary>
    private static string? ReadClassName(string? configPath)
    {
        if (configPath is null || !File.Exists(configPath)) return null;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(configPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;

            foreach (var property in doc.RootElement.EnumerateObject())
            {
                if (property.Name.Equals("className", StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind == JsonValueKind.String)
                    return property.Value.GetString();
            }
        }
        catch (Exception)
        {
            // config.json 坏了也不该挡住数据库导入
        }

        return null;
    }

    private static string ScalarText(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var value = cmd.ExecuteScalar();
        return value is null or DBNull ? string.Empty : Convert.ToString(value) ?? string.Empty;
    }

    private static long ScalarLong(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var value = cmd.ExecuteScalar();
        return value is null or DBNull ? 0 : Convert.ToInt64(value);
    }

    private static void TryDelete(string folder)
    {
        try { Directory.Delete(folder, true); } catch { /* 临时目录清不掉不影响主流程 */ }
    }

    /// <summary>临时目录 + 解出来的库/配置</summary>
    private sealed class StagedData(string root, string dbPath, string? configPath) : IDisposable
    {
        public string DbPath { get; } = dbPath;
        public string? ConfigPath { get; } = configPath;

        public void Dispose() => TryDelete(root);
    }
}

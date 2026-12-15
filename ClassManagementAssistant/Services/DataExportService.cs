using System.IO;
using System.IO.Compression;
using System.Text;
using ClassManagementAssistant.Data;
using Microsoft.Data.Sqlite;

namespace ClassManagementAssistant.Services;

/// <summary>一次导出的结果，供界面提示与自检使用</summary>
/// <param name="ZipPath">生成的压缩包路径</param>
/// <param name="Entries">包内文件清单</param>
/// <param name="StudentCount">快照里的学生数</param>
/// <param name="RecordCount">快照里的积分记录数</param>
/// <param name="SizeBytes">压缩包大小</param>
public sealed record DataExportResult(
    string ZipPath, IReadOnlyList<string> Entries, int StudentCount, int RecordCount, long SizeBytes)
{
    public double SizeKb => Math.Round(SizeBytes / 1024.0, 1);
}

/// <summary>
/// 数据文件导出：把数据库、配置、可读报表打成一个压缩包，方便备份 / 换电脑。
/// 数据库用 SQLite 的 Backup API 取一致性快照——数据库是 WAL 模式，
/// 直接复制 classdata.db 会漏掉还没合并回主文件的记录。
/// </summary>
public static class DataExportService
{
    public const string DbEntry = "classdata.db";
    public const string ConfigEntry = "config.json";
    public const string ReportEntry = "report.xlsx";
    public const string ReadmeEntry = "README.txt";

    public static string DefaultFileName(string className)
        => $"{Sanitize(className)}_数据文件_{DateTime.Now:yyyyMMdd_HHmm}.zip";

    /// <summary>把数据打包导出到 zipPath</summary>
    public static DataExportResult Export(string zipPath, string className)
    {
        var staging = Path.Combine(Path.GetTempPath(), "cma-export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);

        try
        {
            // 1) 数据库一致性快照
            var dbCopy = Path.Combine(staging, DbEntry);
            SnapshotDatabase(dbCopy);

            var (studentCount, recordCount) = CountSnapshot(dbCopy);

            // 2) 配置文件
            if (File.Exists(AppConfig.FilePath))
                File.Copy(AppConfig.FilePath, Path.Combine(staging, ConfigEntry), overwrite: true);

            // 3) 顺手打一份 Excel 报表，不装软件也能看数据
            ExportService.Export(Path.Combine(staging, ReportEntry), className);

            // 4) 说明文件
            File.WriteAllText(Path.Combine(staging, ReadmeEntry), BuildReadme(className, studentCount, recordCount),
                new UTF8Encoding(false));

            var files = new[] { DbEntry, ConfigEntry, ReportEntry, ReadmeEntry }
                .Where(name => File.Exists(Path.Combine(staging, name)))
                .ToList();

            if (File.Exists(zipPath)) File.Delete(zipPath);
            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var name in files)
                    archive.CreateEntryFromFile(Path.Combine(staging, name), name, CompressionLevel.Optimal);
            }

            var entries = files.OrderBy(n => n, StringComparer.Ordinal).ToList();

            return new DataExportResult(zipPath, entries, studentCount, recordCount, new FileInfo(zipPath).Length);
        }
        finally
        {
            try { Directory.Delete(staging, true); } catch { /* 临时目录清不掉不影响导出结果 */ }
        }
    }

    /// <summary>
    /// 用 SQLite Backup API 生成快照：会把 WAL 里未合并的数据一起写进去。
    /// </summary>
    public static void SnapshotDatabase(string destination)
    {
        if (File.Exists(destination)) File.Delete(destination);

        var target = new SqliteConnectionStringBuilder
        {
            DataSource = destination,
            Mode = SqliteOpenMode.ReadWriteCreate,
            // 关掉连接池：池子会一直握着文件句柄，打包时就没法读这个快照了
            Pooling = false
        }.ToString();

        using var source = Db.Open();
        using var copy = new SqliteConnection(target);
        copy.Open();
        source.BackupDatabase(copy);
    }

    /// <summary>数一下快照里到底有多少数据，导出后能立刻验证没漏</summary>
    private static (int Students, int Records) CountSnapshot(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        };

        int students, records;
        using (var conn = new SqliteConnection(builder.ToString()))
        {
            conn.Open();
            students = ScalarInt(conn, "SELECT COUNT(1) FROM Student");
            records = ScalarInt(conn, "SELECT COUNT(1) FROM ScoreRecord");
        }

        // 以 WAL 方式打开会顺手生成 -wal / -shm，打包时不该带上它们
        foreach (var sidecar in new[] { "-wal", "-shm" })
        {
            var path = dbPath + sidecar;
            if (File.Exists(path)) File.Delete(path);
        }

        return (students, records);
    }

    private static int ScalarInt(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var value = cmd.ExecuteScalar();
        return value is null or DBNull ? 0 : Convert.ToInt32(value);
    }

    private static string BuildReadme(string className, int studentCount, int recordCount)
    {
        var version = typeof(DataExportService).Assembly.GetName().Version?.ToString(3) ?? "未知";

        return $"""
班级管理助手 · 数据备份
============================

导出时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}
班级名称：{className}
软件版本：{version}
数据规模：{studentCount} 名学生、{recordCount} 条积分记录

压缩包内容
----------
{DbEntry}      班级数据库（学生、积分、兑换记录）
{ConfigEntry}  配置文件（班级名称、老师姓名、加减分规则、界面设置）
{ReportEntry}  积分报表（用 Excel 打开即可查看）
{ReadmeEntry}  本说明

怎么恢复
--------
方法一（推荐）：打开软件 → 设置 → 数据管理 →「导入数据文件」，
选中这个压缩包即可，导入前会自动把当前数据备份一份到数据目录的 backups 文件夹。

方法二（手工）：
1. 先退出班级管理助手（托盘图标右键 → 退出程序）；
2. 打开数据目录：
   {Db.DataFolder}
3. 把包里的 {DbEntry} 和 {ConfigEntry} 复制进去，覆盖同名文件；
4. 重新启动软件即可。

小提示
------
· 建议每周导出一份，放在网盘或移动硬盘里；
· 只要保留这个压缩包，换电脑后把软件装好，按上面步骤覆盖即可；
· 压缩包里的数据库是导出那一刻的完整快照（含最近的加减分记录）。
""";
    }

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "班级" : name;
    }
}

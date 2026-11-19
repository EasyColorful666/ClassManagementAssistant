using System.IO;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using ClosedXML.Excel;

namespace ClassManagementAssistant.Services;

/// <summary>
/// 一键导出班级报表。
/// 主表「积分详情」：每人一行，按总分排名顺序排列，列出加分合计 / 扣分合计 / 总分。
/// 另有加减分明细、兑换记录、班级概览三张辅助表。
/// </summary>
public static class ExportService
{
    private const string HeaderColor = "#4A57D6";
    private const string ZebraColor = "#F5F7FC";
    private const string PlusColor = "#22C08A";
    private const string MinusColor = "#FF5F6D";
    private const string SignedFormat = "+0;-0;0";

    public static string DefaultFileName(string className) =>
        $"{Sanitize(className)}_积分报表_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";

    public static string Export(string path, string className)
    {
        var students = StudentRepository.GetAll();
        var points = ScoreRepository.GetPointStats();
        var records = ScoreRepository.GetRecords(limit: 100000);
        var redeems = RewardRepository.GetRecords(limit: 100000);

        using var wb = new XLWorkbook();

        // ---------------- 积分详情（主表） ----------------
        var detail = wb.Worksheets.Add("积分详情");
        WritePointDetail(detail, className, students, points);

        // ---------------- 加减分明细 ----------------
        var log = wb.Worksheets.Add("加减分明细");
        WriteScoreLog(log, records);

        // ---------------- 兑换记录 ----------------
        var redeem = wb.Worksheets.Add("兑换记录");
        WriteRedeemLog(redeem, redeems);

        // ---------------- 班级概览 ----------------
        var overview = wb.Worksheets.Add("班级概览");
        WriteOverview(overview, className, students.Count, students.Sum(s => s.TotalScore), records.Count, redeems.Count);

        wb.SaveAs(path);
        return path;
    }

    // ==================== 主表：积分详情 ====================

    private static void WritePointDetail(IXLWorksheet ws, string className,
        List<Student> students, Dictionary<long, (int Plus, int Minus)> points)
    {
        var headers = new[] { "排名", "学号", "姓名", "小组", "加分合计", "扣分合计", "总分" };
        var columnCount = headers.Length;

        // 标题 + 说明
        ws.Cell(1, 1).Value = $"{className} · 积分详情";
        ws.Range(1, 1, 1, columnCount).Merge();
        ws.Cell(1, 1).Style.Font.FontSize = 18;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml(HeaderColor);
        ws.Row(1).Height = 34;

        ws.Cell(2, 1).Value = $"导出时间 {DateTime.Now:yyyy-MM-dd HH:mm} · 共 {students.Count} 名学生 · 按总分从高到低排名";
        ws.Range(2, 1, 2, columnCount).Merge();
        ws.Cell(2, 1).Style.Font.FontSize = 10;
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromHtml("#8A90A2");
        ws.Row(2).Height = 18;

        // 表头
        const int headerRow = 3;
        for (var i = 0; i < columnCount; i++)
            ws.Cell(headerRow, i + 1).Value = headers[i];

        // 按总分降序（同分按姓名拼音），同分并列同名次
        var ordered = students
            .OrderByDescending(s => s.TotalScore)
            .ThenBy(s => s.Name, PinyinSort.NameComparer)
            .ToList();

        var row = headerRow + 1;
        var rankNo = 0;
        var lastScore = int.MinValue;
        var sumPlus = 0;
        var sumMinus = 0;

        for (var i = 0; i < ordered.Count; i++)
        {
            var s = ordered[i];
            if (s.TotalScore != lastScore)
            {
                rankNo = i + 1;
                lastScore = s.TotalScore;
            }

            var pt = points.TryGetValue(s.Id, out var p) ? p : (Plus: 0, Minus: 0);
            sumPlus += pt.Plus;
            sumMinus += pt.Minus;

            ws.Cell(row, 1).Value = rankNo;
            ws.Cell(row, 2).Value = s.StudentNo;
            ws.Cell(row, 3).Value = s.Name;
            ws.Cell(row, 4).Value = string.IsNullOrWhiteSpace(s.GroupName) ? "未分组" : s.GroupName;
            ws.Cell(row, 5).Value = pt.Plus;
            ws.Cell(row, 6).Value = -pt.Minus;   // 存负数，显示为 -N
            ws.Cell(row, 7).Value = s.TotalScore;
            row++;
        }

        var lastDataRow = row - 1;

        // 合计行
        var totalRow = row;
        ws.Cell(totalRow, 1).Value = "合计";
        ws.Range(totalRow, 1, totalRow, columnCount).Merge();
        ws.Cell(totalRow, 1).Style.Font.Bold = true;
        ws.Cell(totalRow, 2).Value = sumPlus;
        ws.Cell(totalRow, 3).Value = -sumMinus;
        ws.Cell(totalRow, 4).Value = sumPlus - sumMinus;
        ws.Cell(totalRow, 5).Value = $"共 {students.Count} 人";
        ws.Cell(totalRow, 6).Value = string.Empty;
        ws.Cell(totalRow, 7).Value = string.Empty;

        // 重新摆一遍：合计行只占 5 列内容，避免错位
        ws.Range(totalRow, 1, totalRow, columnCount).Unmerge();
        ws.Range(totalRow, 1, totalRow, 3).Merge();
        ws.Cell(totalRow, 1).Value = "全班合计";
        ws.Cell(totalRow, 4).Value = $"共 {students.Count} 人";
        ws.Cell(totalRow, 5).Value = sumPlus;
        ws.Cell(totalRow, 6).Value = -sumMinus;
        ws.Cell(totalRow, 7).Value = sumPlus - sumMinus;

        StyleSheet(ws, columnCount, headerRow, totalRow, new[] { 7.0, 12.0, 13.0, 13.0, 12.0, 12.0, 11.0 });

        // 前三名高亮（同分并列最多 5 行，避免大面积染色）
        if (lastDataRow >= headerRow + 1)
        {
            var topEnd = headerRow;
            for (var i = headerRow + 1; i <= lastDataRow; i++)
            {
                var name = ws.Cell(i, 1).GetValue<int>();
                if (name <= 3) topEnd = i;
                else break;
            }

            if (topEnd > headerRow)
            {
                ws.Range(headerRow + 1, 1, topEnd, columnCount).Style.Fill.BackgroundColor =
                    XLColor.FromHtml("#FFF7E0");
            }
        }

        // 数字列：带符号格式 + 正负配色
        ws.Range(headerRow + 1, 5, totalRow, 5).Style.NumberFormat.Format = SignedFormat;
        ws.Range(headerRow + 1, 6, totalRow, 6).Style.NumberFormat.Format = SignedFormat;
        ws.Range(headerRow + 1, 7, totalRow, 7).Style.NumberFormat.Format = SignedFormat;

        ws.Range(headerRow + 1, 5, totalRow, 5).Style.Font.FontColor = XLColor.FromHtml(PlusColor);
        ws.Range(headerRow + 1, 6, totalRow, 6).Style.Font.FontColor = XLColor.FromHtml(MinusColor);
        ApplySignedColor(ws.Range(headerRow + 1, 7, totalRow, 7));

        ws.Range(headerRow + 1, 1, totalRow, 1).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        ws.Range(headerRow + 1, 3, totalRow, 3).Style.Font.Bold = true;
        ws.Range(headerRow + 1, 5, totalRow, 7).Style.Font.Bold = true;
        ws.Range(headerRow + 1, 5, totalRow, 7).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

        // 合计行样式
        ws.Range(totalRow, 1, totalRow, columnCount).Style.Fill.BackgroundColor = XLColor.FromHtml("#EEF3FE");
        ws.Range(totalRow, 1, totalRow, columnCount).Style.Font.Bold = true;
        ws.Range(totalRow, 1, totalRow, columnCount).Style.Border.TopBorder = XLBorderStyleValues.Medium;
        ws.Range(totalRow, 1, totalRow, columnCount).Style.Border.TopBorderColor = XLColor.FromHtml("#C9D6F5");
    }

    // ==================== 加减分明细 ====================

    private static void WriteScoreLog(IXLWorksheet ws, List<ScoreRecord> records)
    {
        var headers = new[] { "时间", "学号", "姓名", "类别", "项目", "分值", "备注" };
        for (var i = 0; i < headers.Length; i++)
            ws.Cell(1, i + 1).Value = headers[i];

        var row = 2;
        foreach (var r in records.OrderBy(r => r.CreatedAt))
        {
            ws.Cell(row, 1).Value = r.CreatedAt.ToString("yyyy-MM-dd HH:mm");
            ws.Cell(row, 2).Value = r.StudentNo;
            ws.Cell(row, 3).Value = r.StudentName;
            ws.Cell(row, 4).Value = r.Category;
            ws.Cell(row, 5).Value = r.RuleName;
            ws.Cell(row, 6).Value = r.Delta;
            ws.Cell(row, 7).Value = r.Remark;
            row++;
        }

        StyleSheet(ws, headers.Length, 1, row - 1, new[] { 18.0, 10.0, 12.0, 10.0, 20.0, 8.0, 30.0 });
        if (row - 1 >= 2) ApplySignedColor(ws.Range(2, 6, row - 1, 6));
    }

    // ==================== 兑换记录 ====================

    private static void WriteRedeemLog(IXLWorksheet ws, List<RedeemRecord> redeems)
    {
        var headers = new[] { "时间", "姓名", "兑换奖品", "消耗积分" };
        for (var i = 0; i < headers.Length; i++)
            ws.Cell(1, i + 1).Value = headers[i];

        var row = 2;
        foreach (var r in redeems.OrderBy(r => r.CreatedAt))
        {
            ws.Cell(row, 1).Value = r.CreatedAt.ToString("yyyy-MM-dd HH:mm");
            ws.Cell(row, 2).Value = r.StudentName;
            ws.Cell(row, 3).Value = r.RewardName;
            ws.Cell(row, 4).Value = r.Cost;
            row++;
        }

        StyleSheet(ws, headers.Length, 1, row - 1, new[] { 18.0, 12.0, 20.0, 10.0 });
    }

    // ==================== 班级概览 ====================

    private static void WriteOverview(IXLWorksheet ws, string className, int studentCount, int totalScore,
        int recordCount, int redeemCount)
    {
        ws.Cell(1, 1).Value = $"{className} · 班级概览";
        ws.Range(1, 1, 1, 4).Merge();
        ws.Cell(1, 1).Style.Font.FontSize = 18;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromHtml(HeaderColor);
        ws.Row(1).Height = 34;

        var rows = new (string Label, object Value)[]
        {
            ("导出时间", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")),
            ("班级", className),
            ("学生人数", studentCount),
            ("班级总积分", totalScore),
            ("人均积分", studentCount == 0 ? 0 : Math.Round((double)totalScore / studentCount, 1)),
            ("积分记录条数", recordCount),
            ("奖品兑换次数", redeemCount),
        };

        var r = 3;
        foreach (var (label, value) in rows)
        {
            ws.Cell(r, 1).Value = label;
            ws.Cell(r, 1).Style.Font.Bold = true;
            ws.Cell(r, 1).Style.Font.FontColor = XLColor.FromHtml("#7C8399");
            ws.Cell(r, 1).Style.Fill.BackgroundColor = XLColor.FromHtml(ZebraColor);
            ws.Cell(r, 2).Value = XLCellValue.FromObject(value);
            r++;
        }

        ws.Column(1).Width = 16;
        ws.Column(2).Width = 26;
        ws.Columns(1, 4).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Rows(3, r - 1).Height = 22;
    }

    // ==================== 通用样式 ====================

    private static void StyleSheet(IXLWorksheet ws, int columnCount, int headerRow, int lastRow, double[] widths)
    {
        if (lastRow < headerRow) lastRow = headerRow;

        var header = ws.Range(headerRow, 1, headerRow, columnCount);
        header.Style.Fill.BackgroundColor = XLColor.FromHtml(HeaderColor);
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Font.Bold = true;
        header.Style.Font.FontSize = 11;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Row(headerRow).Height = 26;

        if (lastRow > headerRow)
        {
            var body = ws.Range(headerRow + 1, 1, lastRow, columnCount);
            body.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            body.Style.Border.BottomBorder = XLBorderStyleValues.Thin;
            body.Style.Border.BottomBorderColor = XLColor.FromHtml("#E8ECF7");

            // 斑马纹（跳过合计行，避免覆盖高亮）
            for (var i = headerRow + 1; i < lastRow; i += 2)
                ws.Range(i, 1, i, columnCount).Style.Fill.BackgroundColor = XLColor.FromHtml(ZebraColor);

            ws.Rows(headerRow + 1, lastRow).Height = 21;
        }

        for (var i = 0; i < widths.Length && i < columnCount; i++)
            ws.Column(i + 1).Width = widths[i];

        ws.SheetView.FreezeRows(headerRow);
        if (lastRow > headerRow) ws.Range(headerRow, 1, lastRow, columnCount).SetAutoFilter();
    }

    /// <summary>正数绿、负数红、零灰</summary>
    private static void ApplySignedColor(IXLRange range)
    {
        range.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        foreach (var cell in range.Cells())
        {
            var v = cell.GetValue<int>();
            cell.Style.Font.FontColor = XLColor.FromHtml(v > 0 ? PlusColor : v < 0 ? MinusColor : "#9AA1B2");
            cell.Style.Font.Bold = true;
        }
    }

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "班级" : name;
    }
}

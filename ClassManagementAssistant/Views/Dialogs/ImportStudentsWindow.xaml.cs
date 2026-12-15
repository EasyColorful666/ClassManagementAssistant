using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;
using ClassManagementAssistant.ViewModels;

namespace ClassManagementAssistant.Views.Dialogs;

/// <summary>
/// 批量导入学生：一行一个学生，一项一列输入框（姓名 / 小组 / 已有加分 / 已有扣分）。
/// 留空 = 用默认值，姓名必填；支持从 Excel 或名单直接粘贴成多行多列。
/// </summary>
public partial class ImportStudentsWindow : Window
{
    private const int ColumnCount = 4;
    private const int InitialRows = 10;
    private const int MinRowsAfterTrim = 6;

    /// <summary>一次粘贴最多铺多少行，防止误贴巨表把界面拖死</summary>
    private const int MaxPasteRows = 500;

    private static readonly string[] ColumnNames = { "姓名", "小组", "加分", "扣分" };

    private readonly ObservableCollection<ImportRowViewModel> _rows = new();

    /// <summary>供自检读取表格内容</summary>
    internal IReadOnlyList<ImportRowViewModel> Rows => _rows;

    public List<Student> Result { get; } = new();

    public ImportStudentsWindow()
    {
        InitializeComponent();

        RowsHost.ItemsSource = _rows;
        for (var i = 0; i < InitialRows; i++) _rows.Add(new ImportRowViewModel());
        Renumber();

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        // TextChanged / 粘贴 都是路由事件，在窗口上挂一次就能覆盖所有单元格
        AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => RefreshSummary()));
        AddHandler(DataObject.PastingEvent, new DataObjectPastingEventHandler(OnCellPasting));

        Loaded += (_, _) =>
        {
            RefreshSummary();
            Dispatcher.BeginInvoke(() => FindCell(0, 0)?.Focus(), DispatcherPriority.Input);
        };
    }

    // ---------------- 行操作 ----------------

    private void OnAddRow(object sender, RoutedEventArgs e)
    {
        AddRow();
        RefreshSummary();
    }

    private ImportRowViewModel AddRow()
    {
        var row = new ImportRowViewModel();
        _rows.Add(row);
        Renumber();
        return row;
    }

    /// <summary>行号跟着实际顺序重排（删行之后尤其需要）</summary>
    private void Renumber()
    {
        for (var i = 0; i < _rows.Count; i++) _rows[i].Number = i + 1;
    }

    /// <summary>保证第 index 行存在（粘贴多行时用）</summary>
    private ImportRowViewModel EnsureRow(int index)
    {
        while (_rows.Count <= index) AddRow();
        return _rows[index];
    }

    private void OnRemoveEmptyRows(object sender, RoutedEventArgs e)
    {
        var empty = _rows.Where(r => !r.HasContent).ToList();
        if (empty.Count == 0)
        {
            MessageWindow.Show(this, "现在没有空行可以删，每一行都填了内容。", "删除空行");
            return;
        }

        foreach (var row in empty) _rows.Remove(row);
        Renumber();

        while (_rows.Count < MinRowsAfterTrim) AddRow();

        RefreshSummary();
        Dispatcher.BeginInvoke(() => FindCell(0, 0)?.Focus(), DispatcherPriority.Input);
    }

    private void OnFillSample(object sender, RoutedEventArgs e) => FillSample();

    /// <summary>填入一组示例（按钮和自检都走这里）</summary>
    internal void FillSample()
    {
        var samples = new[]
        {
            ("张小明", "第一小组", "12", "3"),
            ("李小红", "第一小组", "8", "1"),
            ("王小刚", "第二小组", "15", "5"),
            ("赵小美", "第二小组", "6", "2")
        };

        for (var i = 0; i < samples.Length; i++)
        {
            var (name, group, plus, minus) = samples[i];
            EnsureRow(i).Fill(name, group, plus, minus);
        }

        RefreshSummary();
    }

    // ---------------- 统计 ----------------

    private void RefreshSummary()
    {
        var filled = _rows.Count(r => r.HasContent);
        if (filled == 0)
        {
            CountText.Text = "还没有填写学生";
            return;
        }

        var missingName = _rows.Count(r => r.HasContent && string.IsNullOrWhiteSpace(r.Name));
        var withScore = _rows.Count(r => r.HasContent && (IsScored(r.Plus) || IsScored(r.Minus)));

        var text = $"已填写 {filled} 行";
        if (withScore > 0) text += $"，其中 {withScore} 行带初始积分";
        if (missingName > 0) text += $"（{missingName} 行还缺姓名）";
        CountText.Text = text;

        // 缺姓名时用红色提示，扫一眼就知道还没填完
        CountText.Foreground = missingName > 0
            ? (Brush)FindResource("Brush.Danger")
            : (Brush)FindResource("Brush.TextSecondary");
    }

    private static bool IsScored(string? text) => !string.IsNullOrWhiteSpace(text);

    // ---------------- 键盘：回车往下走一格 ----------------

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.OriginalSource is not TextBox box) return;

        // Ctrl+V 自己接管：整列 / 整块从 Excel 贴过来时按行列铺开，
        // 单个值仍然交给文本框默认处理（此时不置 Handled）。
        if ((e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control) ||
            (e.Key == Key.Insert && Keyboard.Modifiers == ModifierKeys.Shift))
        {
            if (TryReadClipboard(out var clipboard) && TryPasteBlock(box, clipboard))
                e.Handled = true;
            return;
        }

        if (e.Key != Key.Enter) return;

        var rowVm = box.DataContext as ImportRowViewModel;
        if (rowVm is null) return;

        var rowIndex = _rows.IndexOf(rowVm);
        var column = ColumnOf(box);
        if (rowIndex < 0 || column < 0) return;

        e.Handled = true;   // 别让回车触发"导入"按钮

        // Ctrl+回车 才直接导入
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            OnImport(this, new RoutedEventArgs());
            return;
        }

        var next = FindCell(rowIndex + 1, column);
        if (next is not null)
        {
            next.Focus();
            next.SelectAll();
            return;
        }

        // 到最后一行了：补一行再跳过去
        EnsureRow(rowIndex + 1);
        Dispatcher.BeginInvoke(() =>
        {
            var created = FindCell(rowIndex + 1, column);
            created?.Focus();
            created?.SelectAll();
        }, DispatcherPriority.Input);
    }

    // ---------------- 粘贴：整列 / 整块内容按行列铺开 ----------------

    /// <summary>读剪贴板文本。别的程序正占着剪贴板时会抛异常，这里直接放过，别让粘贴炸掉。</summary>
    private static bool TryReadClipboard(out string? text)
    {
        text = null;
        try
        {
            if (!Clipboard.ContainsText()) return false;
            text = Clipboard.GetText();
        }
        catch (Exception)
        {
            return false;
        }

        return !string.IsNullOrEmpty(text);
    }

    /// <summary>
    /// 粘贴入口之一（右键菜单、中键粘贴走这里）。真正的解析在 TryPasteBlock。
    /// </summary>
    private void OnCellPasting(object sender, DataObjectPastingEventArgs e)
    {
        var box = e.OriginalSource as TextBox ?? e.Source as TextBox;
        if (box is null) return;
        if (!e.SourceDataObject.GetDataPresent(DataFormats.UnicodeText, true)) return;

        var text = e.SourceDataObject.GetData(DataFormats.UnicodeText) as string;
        if (TryPasteBlock(box, text)) e.CancelCommand();
    }

    /// <summary>
    /// 把剪贴板文本按行列铺开。
    /// 返回 true 表示"这是表格数据，已经处理完"，调用方要把这次粘贴吃掉；
    /// false 表示只是一个普通的值，交回文本框自己粘贴。
    /// </summary>
    internal bool TryPasteBlock(TextBox box, string? text)
    {
        var grid = ParseBlock(text);
        if (grid is null) return false;

        var rowVm = box.DataContext as ImportRowViewModel;
        if (rowVm is null) return false;

        var rowIndex = _rows.IndexOf(rowVm);
        var column = ColumnOf(box);
        if (rowIndex < 0 || column < 0) return false;

        var truncated = grid.Count > MaxPasteRows;
        if (truncated) grid = grid.Take(MaxPasteRows).ToList();

        // 从 Excel 复制整列时经常把表头一起带上：表头正好等于列名就跳过它
        if (grid.Count > 1 && grid[0].Count == 1 &&
            string.Equals(grid[0][0].Trim(), ColumnNames[column], StringComparison.OrdinalIgnoreCase))
        {
            grid.RemoveAt(0);
            if (grid.Count == 0) return false;
        }

        var appliedRows = 0;
        var appliedColumns = 0;

        for (var r = 0; r < grid.Count; r++)
        {
            var target = EnsureRow(rowIndex + r);
            var values = grid[r];

            for (var c = 0; c < values.Count && column + c < ColumnCount; c++)
            {
                target.SetColumn(column + c, values[c].Trim());
                if (c + 1 > appliedColumns) appliedColumns = c + 1;
            }

            appliedRows = r + 1;
        }

        RefreshSummary();

        // 贴完把最后一行的位置露出来，整列贴几十行时能立刻看到结果
        var lastRow = rowIndex + appliedRows - 1;
        Dispatcher.BeginInvoke(() =>
        {
            var cell = FindCell(lastRow, column);
            cell?.BringIntoView();
        }, DispatcherPriority.Loaded);

        var where = column == 0 && appliedColumns == 1
            ? "「姓名」列"
            : appliedColumns == 1
                ? $"「{ColumnNames[column]}」列"
                : $"从「{ColumnNames[column]}」开始的 {appliedColumns} 列";

        var message = $"已粘贴 {appliedRows} 行到{where}";
        if (truncated) message += $"（超过 {MaxPasteRows} 行，多的没贴）";
        if (appliedRows > 0 && !App.IsDiagnostics) Services.Dialogs.Toast(message);

        return true;
    }

    /// <summary>
    /// 解析剪贴板文本，返回 null 表示"这不是表格，只是个值"。
    /// - Excel 复制整列：每行一个单元格（行间是换行），空单元格保留成空行
    /// - Excel 复制整块：行内以 Tab 分隔
    /// - 形如 CSV 的逗号文本（每行列数一致且至少 3 列）也认，避免"张三，男"被拆开
    /// </summary>
    private static List<List<string>>? ParseBlock(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();

        // Excel 复制时末尾往往多一个换行，只砍掉尾部的空行
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        if (lines.Count == 0) return null;

        // 有 Tab 就是 Excel 的整块复制，行内一律按 Tab 分列
        if (lines.Any(line => line.Contains('\t')))
            return lines.Select(SplitByTab).ToList();

        // 没 Tab：只有"每行列数一致、至少 3 列"的逗号文本才当表格
        var commaParts = lines.Select(SplitByComma).ToList();
        var columnCount = commaParts[0].Count;
        if (columnCount >= 3 && commaParts.All(parts => parts.Count == columnCount))
            return commaParts;

        // 一行一列、没有分隔符 = 就是一个普通的值，别拦着文本框
        if (lines.Count == 1) return null;

        // 剩下的都是"整列复制"：一行就是一个单元格，空行照样占位
        return lines.Select(line => new List<string> { line }).ToList();
    }

    private static List<string> SplitByTab(string line) => line.Split('\t', StringSplitOptions.None).ToList();

    private static List<string> SplitByComma(string line)
        => line.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.None).ToList();

    // ---------------- 导入 ----------------

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var students = Collect(out var errors, out var badRow, out var badColumn);

        if (students.Count == 0 && errors.Count == 0)
        {
            MessageWindow.Show(this, "至少填一名学生的姓名再导入。", "还没有填写");
            Dispatcher.BeginInvoke(() => FindCell(0, 0)?.Focus(), DispatcherPriority.Input);
            return;
        }

        if (errors.Count > 0)
        {
            var message = string.Join("\n", errors.Take(6));
            if (errors.Count > 6) message += $"\n…还有 {errors.Count - 6} 处没填好";
            MessageWindow.Show(this, message, "还有几处需要修改");

            var cell = FindCell(badRow, badColumn);
            if (cell is not null)
            {
                cell.Focus();
                cell.SelectAll();
            }
            return;
        }

        Result.Clear();
        Result.AddRange(students);
        DialogResult = true;
    }

    /// <summary>
    /// 把表格收集成学生列表。留空的项按默认值处理，姓名必填。
    /// badRow / badColumn 是第一条错误的单元格位置（从 0 起），用于把光标放过去。
    /// </summary>
    internal List<Student> Collect(out List<string> errors, out int badRow, out int badColumn)
    {
        errors = new List<string>();
        badRow = -1;
        badColumn = -1;

        var students = new List<Student>();
        var seed = 0;

        foreach (var row in _rows.Where(r => r.HasContent))
        {
            var number = _rows.IndexOf(row) + 1;   // 行号按真实行算，方便用户对照表格

            if (string.IsNullOrWhiteSpace(row.Name))
            {
                errors.Add($"第 {number} 行：姓名不能为空");
                if (badRow < 0) { badRow = number - 1; badColumn = 0; }
                continue;
            }

            if (!TryParseScore(row.Plus, out var plus, out var plusError))
            {
                errors.Add($"第 {number} 行：加分「{row.Plus.Trim()}」{plusError}");
                if (badRow < 0) { badRow = number - 1; badColumn = 2; }
                continue;
            }

            if (!TryParseScore(row.Minus, out var minus, out var minusError))
            {
                errors.Add($"第 {number} 行：扣分「{row.Minus.Trim()}」{minusError}");
                if (badRow < 0) { badRow = number - 1; badColumn = 3; }
                continue;
            }

            students.Add(new Student
            {
                Name = row.Name.Trim(),
                GroupName = row.GroupName.Trim(),
                Gender = "男",
                AvatarSeed = seed++ % AvatarPalette.Count,
                CreatedAt = DateTime.Now,
                InitPlus = plus,
                InitMinus = minus
            });
        }

        return students;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    /// <summary>解析分值：留空 = 0；允许 "+12"、"12分"、"-3"（取绝对值）</summary>
    private static bool TryParseScore(string? text, out int value, out string error)
    {
        value = 0;
        error = string.Empty;

        var raw = (text ?? string.Empty).Trim();
        if (raw.Length == 0) return true;

        raw = raw.TrimEnd('分').Trim();
        raw = raw.TrimStart('+', '＋');
        if (raw.StartsWith('-') || raw.StartsWith('－')) raw = raw[1..].Trim();

        if (!int.TryParse(raw, out var parsed))
        {
            error = "不是有效数字";
            return false;
        }

        if (Math.Abs(parsed) > 100000)
        {
            error = "太大了";
            return false;
        }

        value = Math.Abs(parsed);
        return true;
    }

    // ---------------- 单元格定位 ----------------

    /// <summary>行 Grid 里 TextBox 的列号是 2/4/6/8，换算成 0~3</summary>
    private static int ColumnOf(TextBox box) => Grid.GetColumn(box) switch
    {
        2 => 0,
        4 => 1,
        6 => 2,
        8 => 3,
        _ => -1
    };

    /// <summary>按行号/列号取单元格（也用于自检）</summary>
    internal TextBox? FindCell(int row, int column)
    {
        if (row < 0 || row >= _rows.Count) return null;
        if (RowsHost.ItemContainerGenerator.ContainerFromIndex(row) is not DependencyObject container) return null;

        return FindBoxes(container).FirstOrDefault(box => ColumnOf(box) == column);
    }

    private static IEnumerable<TextBox> FindBoxes(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBox box)
            {
                yield return box;
                continue;
            }

            foreach (var nested in FindBoxes(child)) yield return nested;
        }
    }
}

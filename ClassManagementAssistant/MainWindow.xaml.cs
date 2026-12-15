using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Services;
using ClassManagementAssistant.ViewModels;

namespace ClassManagementAssistant;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;

        Loaded += (_, _) =>
        {
            // 诊断用：--shot[:页面] 渲染界面截图后退出
            var shotArg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--shot"));
            if (shotArg is not null)
            {
                var page = shotArg.Contains(':') ? shotArg.Split(':')[1] : "students";
                DemoData.Seed();
                _viewModel.Initialize();

                if (page == "export")
                {
                    try
                    {
                        Directory.CreateDirectory(@"C:\temp\shots");
                        ExportService.Export(@"C:\temp\shots\report.xlsx",
                            AppConfig.Current.ClassName);
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText(@"C:\temp\shots\export_error.txt", ex.ToString());
                    }

                    Application.Current.Shutdown();
                    return;
                }

                // 验证：添加学生时预设加分/扣分，是否生成初始记录并算进总分
                if (page == "initdemo")
                {
                    var demo = new Models.Student
                    {
                        Name = "测试导入生",
                        GroupName = "第五小组",
                        Gender = "女",
                        AvatarSeed = 5,
                        CreatedAt = DateTime.Now,
                        InitPlus = 12,
                        InitMinus = 3
                    };

                    // 诊断可重复执行：先清掉上一次插入的测试学生
                    foreach (var old in StudentRepository.GetAll().Where(x => x.Name == "测试导入生"))
                        StudentRepository.Delete(old.Id);

                    var newId = StudentRepository.Add(demo);
                    var points = ScoreRepository.GetPointStats();
                    var (plus, minus) = points.TryGetValue(newId, out var p) ? p : (0, 0);
                    var records = ScoreRepository.GetRecords(studentId: newId);
                    var total = StudentRepository.GetAll().FirstOrDefault(x => x.Id == newId)?.TotalScore ?? 0;

                    var sb = new System.Text.StringBuilder();
                    sb.AppendLine($"newId={newId} totalScore={total} plus={plus} minus={minus}");
                    foreach (var r in records)
                        sb.AppendLine($"record: {r.Category} {r.RuleName} {r.Delta} {r.Remark}");

                    // 规则 CRUD 是否落到 config.json
                    var ruleId = ScoreRepository.AddRule(new Models.ScoreRule
                    {
                        Name = "测试规则",
                        Delta = 3,
                        Category = Models.ScoreCategory.Praise,
                        Icon = "⭐"
                    });
                    var reloaded = AppConfig.Reload().ScoreRules.FirstOrDefault(x => x.Id == ruleId);
                    sb.AppendLine($"addRule id={ruleId} persisted={(reloaded is not null)} name={reloaded?.Name} delta={reloaded?.Delta}");
                    ScoreRepository.DeleteRule(ruleId);
                    sb.AppendLine($"afterDelete count={AppConfig.Current.ScoreRules.Count}");

                    // 名单解析：行内分值优先，整行无分值才用默认值
                    var parsed = StudentListParser.Parse(
                        "张小明 第一小组 +12 -3\n李小红\n王小刚,第二小组,-5", defaultPlus: 2, defaultMinus: 1);
                    foreach (var stu in parsed)
                        sb.AppendLine($"parsed: {stu.Name} group={stu.GroupName} +{stu.InitPlus} -{stu.InitMinus}");

                    Directory.CreateDirectory(@"C:\temp\shots");
                    File.WriteAllText(@"C:\temp\shots\init.txt", sb.ToString());

                    _viewModel.Students.Refresh();
                    _viewModel.SelectedNav = "students";
                    Dispatcher.BeginInvoke(() =>
                    {
                        SaveVisual(this, "initdemo");
                        Application.Current.Shutdown();
                    }, DispatcherPriority.ContextIdle);
                    return;
                }

                // 验证：数据文件导出（数据库快照 + 配置 + 报表 → zip）
                if (page == "dataexport")
                {
                    Directory.CreateDirectory(@"C:\temp\shots");
                    var sb = new System.Text.StringBuilder();

                    try
                    {
                        var zip = @"C:\temp\shots\datapackage.zip";
                        var result = DataExportService.Export(zip, AppConfig.Current.ClassName);

                        sb.AppendLine($"zip={result.ZipPath}");
                        sb.AppendLine($"size={result.SizeBytes} bytes ({result.SizeKb} KB)");
                        sb.AppendLine($"snapshot students={result.StudentCount} records={result.RecordCount}");
                        sb.AppendLine($"live     students={StudentRepository.Count()} records={ScoreRepository.CountRecords()}");
                        sb.AppendLine($"entries={string.Join(", ", result.Entries)}");

                        // 真打开压缩包核对内容，而不是只看返回值
                        using var archive = System.IO.Compression.ZipFile.OpenRead(zip);
                        foreach (var entry in archive.Entries)
                            sb.AppendLine($"  entry {entry.FullName} {entry.Length} bytes");
                    }
                    catch (Exception ex)
                    {
                        sb.AppendLine("EXCEPTION " + ex);
                    }

                    File.WriteAllText(@"C:\temp\shots\dataexport.txt", sb.ToString());
                    Application.Current.Shutdown();
                    return;
                }

                // 验证「批量导入」端到端：真的收表 → 真的写库 → 真的能看到
                if (page == "importdb")
                {
                    Directory.CreateDirectory(@"C:\temp\shots");
                    var log = new System.Text.StringBuilder();

                    var before = StudentRepository.Count();
                    var recordsBefore = ScoreRepository.CountRecords();

                    var importer = new Views.Dialogs.ImportStudentsWindow();
                    importer.FillSample();

                    var students = importer.Collect(out var errors, out _, out _);
                    log.AppendLine($"collect: students={students.Count} errors={errors.Count}");

                    StudentRepository.AddRange(students);

                    var after = StudentRepository.Count();
                    log.AppendLine($"db: before={before} after={after} added={after - before} " +
                                   $"records {recordsBefore} -> {ScoreRepository.CountRecords()}");

                    foreach (var s in StudentRepository.GetAll())
                        log.AppendLine($"  {s.Name} / {s.GroupName} / {s.TotalScore} 分");

                    File.WriteAllText(@"C:\temp\shots\importdb.txt", log.ToString());
                    Application.Current.Shutdown();
                    return;
                }

                // 验证「导入数据文件」：导出 → 故意改库 → 导入恢复 → 数据回到导出那一刻
                if (page == "importdata")
                {
                    Directory.CreateDirectory(@"C:\temp\shots");
                    var log = new System.Text.StringBuilder();

                    try
                    {
                        var zip = @"C:\temp\shots\restore_src.zip";
                        var exported = DataExportService.Export(zip, AppConfig.Current.ClassName);
                        log.AppendLine($"export: students={exported.StudentCount} records={exported.RecordCount} " +
                                       $"size={exported.SizeKb}KB");

                        // 导出后再加一个人，制造"比备份多出来的数据"
                        StudentRepository.Add(new Models.Student
                        {
                            Name = "导出后新增",
                            GroupName = "第三小组",
                            Gender = "男",
                            AvatarSeed = 2,
                            CreatedAt = DateTime.Now
                        });
                        log.AppendLine($"after add: students={StudentRepository.Count()}");

                        var info = DataRestoreService.Inspect(zip);
                        log.AppendLine($"inspect: kind={info.KindText} class={info.ClassName} " +
                                       $"students={info.StudentCount} records={info.RecordCount} " +
                                       $"hasConfig={info.HasConfig} at={info.ExportedAt:yyyy-MM-dd HH:mm}");

                        // 配置也要一起恢复：先故意改掉班级名
                        AppConfig.Save(c => c.ClassName = "临时改坏的班级");
                        log.AppendLine($"config before restore: {AppConfig.Reload().ClassName}");

                        // 不是数据文件的 zip 必须被挡住，不能把用户数据清了
                        var bad = @"C:\temp\shots\restore_bad.zip";
                        if (File.Exists(bad)) File.Delete(bad);
                        using (var archive = System.IO.Compression.ZipFile.Open(
                                   bad, System.IO.Compression.ZipArchiveMode.Create))
                            archive.CreateEntry("readme.txt");

                        try
                        {
                            DataRestoreService.Inspect(bad);
                            log.AppendLine("bad zip: 居然通过了（不对）");
                        }
                        catch (Exception ex)
                        {
                            log.AppendLine($"bad zip rejected: {ex.Message}");
                            log.AppendLine($"bad zip still alive: students={StudentRepository.Count()}");
                        }

                        var result = DataRestoreService.Restore(zip);
                        log.AppendLine($"restore: students={result.StudentCount} records={result.RecordCount} " +
                                       $"class={result.ClassName}");
                        log.AppendLine($"restore: backup={System.IO.Path.GetFileName(result.BackupPath)} " +
                                       $"exists={File.Exists(result.BackupPath)}");
                        log.AppendLine($"after restore live: students={StudentRepository.Count()} " +
                                       $"records={ScoreRepository.CountRecords()} " +
                                       $"className={AppConfig.Reload().ClassName}");

                        var reopened = StudentRepository.GetAll();
                        log.AppendLine($"reopened: {reopened.Count} students, first={reopened.FirstOrDefault()?.Name}");
                    }
                    catch (Exception ex)
                    {
                        log.AppendLine("EXCEPTION " + ex);
                    }

                    File.WriteAllText(@"C:\temp\shots\importdata.txt", log.ToString());
                    Application.Current.Shutdown();
                    return;
                }

                // 验证悬浮球单击的开关行为：开着→收起，关着→打开，最小化也算关着
                if (page == "balltoggle")
                {
                    _ = CheckBallToggleAsync();
                    return;
                }

                // 验证小组筛选：真去操作下拉框，而不是只改 VM 属性
                if (page == "groupsel")
                {
                    Directory.CreateDirectory(@"C://temp//shots");
                    _viewModel.SelectedNav = "students";

                    var sb = new System.Text.StringBuilder();
                    Dispatcher.BeginInvoke(() =>
                    {
                        var combo = FindChild<System.Windows.Controls.ComboBox>(this, "GroupFilter");
                        sb.AppendLine(combo is null ? "combo=null" : "combo=ok");
                        if (combo is null)
                        {
                            File.WriteAllText(@"C://temp//shots//groupsel.txt", sb.ToString());
                            Application.Current.Shutdown();
                            return;
                        }

                        sb.AppendLine("items=" + string.Join(" / ", combo.Items.Cast<object>()));
                        combo.SelectedItem = "第一小组";   // 等同于用户在下拉框里点一下

                        Dispatcher.BeginInvoke(() =>
                        {
                            sb.AppendLine($"after pick: combo={combo.SelectedItem} vm={_viewModel.Students.SelectedGroup} " +
                                          $"count={_viewModel.Students.Students.Count} " +
                                          $"allMatch={_viewModel.Students.Students.All(s => s.GroupName == "第一小组")}");

                            combo.SelectedIndex = 0;        // 再点回"全部"
                            Dispatcher.BeginInvoke(() =>
                            {
                                sb.AppendLine($"back to all: combo={combo.SelectedItem} vm={_viewModel.Students.SelectedGroup} " +
                                              $"count={_viewModel.Students.Students.Count}");

                                // 再选一次小组，用于截图展示
                                combo.SelectedItem = "第一小组";
                                Dispatcher.BeginInvoke(() =>
                                {
                                    sb.AppendLine($"final: combo={combo.SelectedItem} vm={_viewModel.Students.SelectedGroup} " +
                                                  $"count={_viewModel.Students.Students.Count}");
                                    sb.AppendLine(this.Icon is null ? "windowIcon=null" : $"windowIcon={this.Icon.Width}x{this.Icon.Height}");
                                    File.WriteAllText(@"C://temp//shots//groupsel.txt", sb.ToString());

                                    Dispatcher.BeginInvoke(() =>
                                    {
                                        SaveVisual(this, "groupsel");
                                        Application.Current.Shutdown();
                                    }, DispatcherPriority.ContextIdle);
                                }, DispatcherPriority.ApplicationIdle);
                            }, DispatcherPriority.ApplicationIdle);
                        }, DispatcherPriority.ApplicationIdle);
                    }, DispatcherPriority.ApplicationIdle);
                    return;
                }

                // 验证托盘图标 + 悬浮球 + "关窗后后台驻留"
                if (page == "shell")
                {
                    Directory.CreateDirectory(@"C:\temp\shots");
                    var sb = new System.Text.StringBuilder();

                    try
                    {
                        using var icon = AppIcon.Create();
                        using var bitmap = icon.ToBitmap();
                        bitmap.Save(@"C:\temp\shots\appicon.png", System.Drawing.Imaging.ImageFormat.Png);
                        sb.AppendLine($"icon ok {bitmap.Width}x{bitmap.Height}");

                        // 托盘实际显示的是 16/24 像素，放大 8 倍看看"班"字还认不认得出
                        using var small = new System.Drawing.Icon(icon, new System.Drawing.Size(16, 16));
                        using var smallBmp = small.ToBitmap();
                        using var zoom = new System.Drawing.Bitmap(128, 128);
                        using (var g = System.Drawing.Graphics.FromImage(zoom))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                            g.DrawImage(smallBmp, 0, 0, 128, 128);
                        }
                        zoom.Save(@"C:\temp\shots\appicon16.png", System.Drawing.Imaging.ImageFormat.Png);
                        sb.AppendLine($"small icon ok {smallBmp.Width}x{smallBmp.Height}");
                    }
                    catch (Exception ex)
                    {
                        sb.AppendLine($"icon failed: {ex.Message}");
                    }

                    ShellIntegration.Install(this);
                    Dispatcher.BeginInvoke(() =>
                    {
                        var ball = Application.Current.Windows
                            .OfType<Views.FloatingBallWindow>().FirstOrDefault();
                        sb.AppendLine(ball is null
                            ? "ball missing"
                            : $"ball L={ball.Left:F0} T={ball.Top:F0} W={ball.ActualWidth:F0} H={ball.ActualHeight:F0} " +
                              $"visible={ball.IsVisible} dimmedOpacity={ball.Opacity:F2}");

                        if (ball is not null) SaveBallPreview(ball, "ball");

                        // 等价于点关闭按钮后的效果
                        ShellIntegration.HideMain();
                        sb.AppendLine($"afterHide mainVisible={IsVisible}");

                        ShellIntegration.ShowMain();
                        sb.AppendLine($"afterShowMain mainVisible={IsVisible} active={IsActive} " +
                                      $"ballOpacity={(Application.Current.Windows.OfType<Views.FloatingBallWindow>().FirstOrDefault()?.Opacity ?? -1):F2}");

                        ShellIntegration.SetBallVisible(false);
                        sb.AppendLine($"afterHideBall ballWindows={Application.Current.Windows.OfType<Views.FloatingBallWindow>().Count()} " +
                                      $"configVisible={AppConfig.Current.FloatingBallVisible}");

                        ShellIntegration.SetBallVisible(true);
                        sb.AppendLine($"afterShowBall ballWindows={Application.Current.Windows.OfType<Views.FloatingBallWindow>().Count()}");

                        // 位置写盘检查
                        ShellIntegration.ResetBallPosition();
                        var cfg = AppConfig.Reload();
                        sb.AppendLine($"config ballLeft={cfg.FloatBallLeft} ballTop={cfg.FloatBallTop} closeToTray={cfg.CloseToTray}");

                        File.WriteAllText(@"C:\temp\shots\shell.txt", sb.ToString());
                        App.ExitApp();
                    }, DispatcherPriority.ApplicationIdle);
                    return;
                }

                // 验证"一列一项"的导入表格：示例填充 / 校验 / 行号提示
                if (page == "importfilled")
                {
                    var importer = new Views.Dialogs.ImportStudentsWindow();
                    importer.FillSample();
                    importer.Show();

                    Dispatcher.BeginInvoke(() =>
                    {
                        Directory.CreateDirectory(@"C:\temp\shots");
                        var log = new System.Text.StringBuilder();

                        var ok = importer.Collect(out var okErrors, out var okRow, out var okCol);
                        log.AppendLine($"valid: count={ok.Count} errors={okErrors.Count}");
                        foreach (var s in ok)
                            log.AppendLine($"  {s.Name} group={s.GroupName} +{s.InitPlus} -{s.InitMinus}");

                        // 故意留空姓名 + 加分写汉字，检查行号提示和光标定位
                        importer.Rows[1].Name = string.Empty;
                        importer.Rows[2].Plus = "abc";
                        importer.Rows[4].Minus = "-6";

                        var bad = importer.Collect(out var badErrors, out var badRow, out var badColumn);
                        log.AppendLine($"invalid: count={bad.Count} errors={badErrors.Count} " +
                                       $"firstBadRow={badRow} firstBadColumn={badColumn}");
                        foreach (var err in badErrors) log.AppendLine($"  {err}");

                        // 粘贴自检：整列 / 整块 / 单值都要对
                        var target = importer.FindCell(0, 0);
                        if (target is not null)
                        {
                            // 1) Excel 复制一整列（25 行，末尾带换行）
                            var oneColumn = string.Join("\r\n", Enumerable.Range(1, 25).Select(i => $"学生{i}")) + "\r\n";
                            var handled = importer.TryPasteBlock(target, oneColumn);
                            log.AppendLine($"paste column: handled={handled} rows={importer.Rows.Count} " +
                                           $"first={importer.Rows[0].Name} last={importer.Rows[24].Name}");

                            // 2) 整列中间有空单元格：空位要留白，后面的不能往上挤
                            importer.TryPasteBlock(target, "甲\r\n\r\n丙\r\n");
                            log.AppendLine($"paste blank: r1={importer.Rows[0].Name} r2=[{importer.Rows[1].Name}] r3={importer.Rows[2].Name}");

                            // 3) 单个值、带逗号的名字：不该被当成表格
                            log.AppendLine($"single: handled={importer.TryPasteBlock(target, "张三")}");
                            log.AppendLine($"name-comma: handled={importer.TryPasteBlock(target, "张三，男")}");

                            // 4) 整块 3 行 3 列（Excel 的 Tab 分隔）
                            importer.TryPasteBlock(target,
                                "甲同学\t11\t第一小组\r\n乙同学\t12\t第一小组\r\n丙同学\t13\t第二小组");
                            log.AppendLine($"paste block: r1={importer.Rows[0].Name}/{importer.Rows[0].GroupName}");

                            // 5) 带表头的整列：表头「姓名」要自动跳过
                            importer.TryPasteBlock(target, "姓名\r\n庚同学\r\n辛同学");
                            log.AppendLine($"with header: r1={importer.Rows[0].Name} r2={importer.Rows[1].Name}");

                            // 6) 一行 5 列的 CSV
                            var csv = importer.TryPasteBlock(target, "丁同学,14,第三小组,+9,-2");
                            log.AppendLine($"csv: handled={csv} r1={importer.Rows[0].Name}/{importer.Rows[0].Plus}/{importer.Rows[0].Minus}");

                            // 7) 真实 Pasting 事件路径（右键菜单粘贴走这条）
                            var data = new DataObject();
                            data.SetData(DataFormats.UnicodeText, "戊同学\r\n己同学\r\n");
                            var pasting = new DataObjectPastingEventArgs(data, false, DataFormats.UnicodeText);
                            target.RaiseEvent(pasting);
                            log.AppendLine($"event pasting: cancelled={pasting.CommandCancelled} " +
                                           $"r1={importer.Rows[0].Name} r2={importer.Rows[1].Name}");
                        }

                        File.WriteAllText(@"C:\temp\shots\importfilled.txt", log.ToString());

                        // 恢复成干净的示例再截图
                        foreach (var row in importer.Rows) row.Clear();
                        importer.FillSample();

                        Dispatcher.BeginInvoke(() =>
                        {
                            SaveVisual(importer, "importfilled");
                            Application.Current.Shutdown();
                        }, DispatcherPriority.ContextIdle);
                    }, DispatcherPriority.ApplicationIdle);
                    return;
                }

                Window? dialog = page switch
                {
                    "wizard" => BuildWizardShot(),
                    "timer" => new Views.Dialogs.TimerWindow(),
                    "score" => new Views.Dialogs.ScorePanelWindow(
                        new ScorePanelViewModel(_viewModel.Students.Students.Take(2).ToList())),
                    "random" => new Views.Dialogs.RandomPickWindow(StudentRepository.GetAll()),
                    "editor" => new Views.Dialogs.StudentEditorWindow(StudentRepository.GetAll().FirstOrDefault()),
                    "studentadd" => new Views.Dialogs.StudentEditorWindow(null),
                    "import" => new Views.Dialogs.ImportStudentsWindow(),
                    "rewardedit" => new Views.Dialogs.RewardEditorWindow(null),
                    _ => null
                };

                if (dialog is not null)
                {
                    dialog.Show();
                    Dispatcher.BeginInvoke(() =>
                    {
                        SaveVisual(dialog, page);
                        Application.Current.Shutdown();
                    }, DispatcherPriority.ContextIdle);
                    return;
                }

                // 验证触控屏「划动滚动」：每页的 ScrollViewer 都要能拖内容滚，而不是只能拖滚动条
                if (page == "scrollpan")
                {
                    RunScrollPanCheck();
                    return;
                }

                // 验证听写页：选词 / 听写中 / 回顾三个阶段（全程静音，不真播放）
                if (page is "dictation" or "dictationrun" or "dictationreview")
                {
                    _viewModel.SelectedNav = "dictation";
                    _ = CheckDictationAsync(page);
                    return;
                }

                var nav = page switch
                {
                    "search" or "surname" or "surnamepick" or "toast" or "selectmode" => "students",
                    "settingsfull" => "settings",
                    _ => page
                };
                _viewModel.SelectedNav = nav;

                // 设置页比一屏高：滚到底再截，确认数据管理区完整
                if (page == "settingsfull")
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        FindScrollViewer(this)?.ScrollToEnd();
                        Dispatcher.BeginInvoke(() =>
                        {
                            SaveVisual(this, page);
                            Application.Current.Shutdown();
                        }, DispatcherPriority.ContextIdle);
                    }, DispatcherPriority.ContextIdle);
                    return;
                }

                // 验证「保存设置」真的写进 config.json 而不是数据库
                if (page == "saveconf")
                {
                    _viewModel.Settings.Refresh();
                    _viewModel.Settings.ClassName = "配置写入测试班";
                    _viewModel.Settings.TeacherName = "配置测试老师";
                    _viewModel.Settings.SaveCommand.Execute(null);
                    AppConfig.Reload();   // 从磁盘重新读取，确认落盘内容
                    Application.Current.Shutdown();
                    return;
                }
                if (page == "search") _viewModel.Students.FilterText = "周";
                if (page == "surname") _viewModel.Students.IsSurnamePanelOpen = true;
                if (page == "surnamepick")
                {
                    _viewModel.Students.IsSurnamePanelOpen = true;
                    _viewModel.Students.SelectedSurname = "周";
                }

                // 验证批量选择模式：每张卡片都要露出勾选框（勾上 / 未勾）
                if (page == "selectmode")
                {
                    _viewModel.Students.IsSelectMode = true;
                    foreach (var s in _viewModel.Students.Students.Take(3)) s.IsSelected = true;

                    Dispatcher.BeginInvoke(() =>
                    {
                        Directory.CreateDirectory(@"C:\temp\shots");
                        var log = new System.Text.StringBuilder();
                        log.AppendLine($"selectMode={_viewModel.Students.IsSelectMode} " +
                                       $"selected={_viewModel.Students.SelectedCount} " +
                                       $"total={_viewModel.Students.Students.Count}");

                        // 直接数渲染树里的勾选框：可见数量必须等于卡片总数
                        var boxes = new List<FrameworkElement>();
                        CollectByName(this, "Check", boxes);
                        log.AppendLine($"checkboxes={boxes.Count} " +
                                       $"visible={boxes.Count(b => b.Visibility == Visibility.Visible)}");
                        var glyphs = new List<FrameworkElement>();
                        CollectByName(this, "CheckGlyph", glyphs);
                        log.AppendLine($"glyphs visible={glyphs.Count(g => g.Visibility == Visibility.Visible)}");
                        var rings = new List<FrameworkElement>();
                        CollectByName(this, "Ring", rings);
                        log.AppendLine($"rings visible={rings.Count(r => r.Visibility == Visibility.Visible)}");

                        File.WriteAllText(@"C:\temp\shots\selectmode.txt", log.ToString());
                        SaveVisual(this, "selectmode");
                        Application.Current.Shutdown();
                    }, DispatcherPriority.ContextIdle);
                    return;
                }

                if (page == "toast")
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        Views.Dialogs.ToastWindow.ShowToast(this, "陈小乐 认真听讲 +1", "完成");
                        Dispatcher.BeginInvoke(() =>
                        {
                            var toast = Application.Current.Windows
                                .OfType<Views.Dialogs.ToastWindow>().LastOrDefault();
                            var sb = new System.Text.StringBuilder();
                            sb.AppendLine($"owner  L={Left:F1} T={Top:F1} W={ActualWidth:F1} H={ActualHeight:F1} " +
                                          $"R={Left + ActualWidth:F1} B={Top + ActualHeight:F1}");
                            if (toast is not null)
                            {
                                var visualRight = toast.Left + toast.ActualWidth - 22;
                                var visualBottom = toast.Top + toast.ActualHeight - 22;
                                sb.AppendLine($"toast  L={toast.Left:F1} T={toast.Top:F1} " +
                                              $"W={toast.ActualWidth:F1} H={toast.ActualHeight:F1}");
                                sb.AppendLine($"gapRight={Left + ActualWidth - visualRight:F1}");
                                sb.AppendLine($"gapBottom={Top + ActualHeight - visualBottom:F1}");
                                SaveVisual(toast, "toast");
                            }

                            File.WriteAllText(@"C:\temp\shots\toast.txt", sb.ToString());
                            Application.Current.Shutdown();
                        }, DispatcherPriority.ContextIdle);
                    }, DispatcherPriority.ContextIdle);
                    return;
                }

                if (page == "typing")
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        var box = FindTextBox(this, "SearchBox");
                        if (box is not null)
                        {
                            box.Focus();
                            box.Text = "周";
                        }

                        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                        timer.Tick += (_, _) =>
                        {
                            timer.Stop();
                            SaveVisual(this, "typing");
                            Application.Current.Shutdown();
                        };
                        timer.Start();
                    }, DispatcherPriority.ContextIdle);
                    return;
                }

                Dispatcher.BeginInvoke(() =>
                {
                    SaveVisual(this, page);
                    Application.Current.Shutdown();
                }, DispatcherPriority.ContextIdle);
                return;
            }

            _viewModel.Initialize();

            // 托盘图标 + 桌面悬浮球：只在正式运行时装，截图自检流程不碰这些
            if (!App.IsDiagnostics) ShellIntegration.Install(this);

            // 诊断用：--closetest 走真实的"点关闭按钮"流程，验证不会退出程序
            if (Environment.GetCommandLineArgs().Any(a => a == "--closetest"))
            {
                Dispatcher.BeginInvoke(async () =>
                {
                    Directory.CreateDirectory(@"C:\temp\shots");
                    var log = new System.Text.StringBuilder();

                    log.AppendLine($"before: visible={IsVisible} state={WindowState} tray={ShellIntegration.IsHiddenToTray}");
                    Close();                                    // 等同点右上角 ✕
                    await Task.Delay(500);
                    log.AppendLine($"afterClose: visible={IsVisible} tray={ShellIntegration.IsHiddenToTray}");
                    log.AppendLine("windows=" + string.Join(",", Application.Current.Windows
                        .OfType<Window>().Select(w => w.GetType().Name)));

                    ShellIntegration.ShowMain();                // 等同点悬浮球 / 托盘图标
                    await Task.Delay(500);
                    log.AppendLine($"afterShowMain: visible={IsVisible} state={WindowState} tray={ShellIntegration.IsHiddenToTray}");

                    File.WriteAllText(@"C:\temp\shots\closetest.txt", log.ToString());
                    App.ExitApp();
                }, DispatcherPriority.ApplicationIdle);
            }

            // 首次使用：弹出设置向导；之后自动检查一次更新（有新版本才询问，离线静默）
            Dispatcher.BeginInvoke(async () =>
            {
                if (Dialogs.ShouldShowWizard() && Dialogs.ShowWizard()) _viewModel.ReloadAfterSetup();
                if (!App.IsDiagnostics) await AutoCheckUpdateAsync();
            }, DispatcherPriority.ApplicationIdle);
        };
    }

    /// <summary>
    /// 启动后自动检查更新：延迟几秒再查，接口失败/离线保持安静；
    /// 只有发现比当前新的版本、且这个版本还没提示过，才弹一次询问。
    /// </summary>
    private async Task AutoCheckUpdateAsync()
    {
        try
        {
            var args = Environment.GetCommandLineArgs();
            if (args.Any(a => a.Equals("--no-update", StringComparison.OrdinalIgnoreCase)
                              || a.Equals("--closetest", StringComparison.OrdinalIgnoreCase)))
                return;

            await Task.Delay(TimeSpan.FromSeconds(5));
            if (App.ExitRequested) return;

            var info = await UpdateService.FetchLatestAsync();
            if (!UpdateService.IsNewerThanCurrent(info.Version)) return;
            if (string.Equals(AppConfig.Current.LastNotifiedUpdate, info.Version, StringComparison.OrdinalIgnoreCase))
                return;

            var url = UpdateService.PickDownloadUrl(info);
            if (string.IsNullOrWhiteSpace(url)) return;

            var open = Dialogs.Confirm(
                $"发现新版本 v{info.Version}（当前 v{UpdateService.CurrentVersionText}）。\n\n是否打开下载页面？",
                "发现新版本");
            AppConfig.Save(c => c.LastNotifiedUpdate = info.Version);
            if (open) UpdateService.OpenDownload(url);
        }
        catch
        {
            // 离线、接口限流、超时等：自动检查保持安静，免得每次开机都弹错误
        }
    }

    private Views.Dialogs.SetupWizardWindow BuildWizardShot()
    {
        AppConfig.Save(c => c.FirstRunDone = false);
        return new Views.Dialogs.SetupWizardWindow();
    }

    /// <summary>诊断用：把透明背景的悬浮球合成到浅灰底上，方便肉眼检查</summary>
    private void SaveBallPreview(Views.FloatingBallWindow ball, string name)
    {
        ball.UpdateLayout();

        var width = (int)Math.Max(ball.ActualWidth, 80);
        var height = (int)Math.Max(ball.ActualHeight, 80);

        var shot = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        shot.Render(ball);

        const int pad = 30;
        var canvas = new DrawingVisual();
        using (var dc = canvas.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xEC, 0xF1, 0xF8)), null,
                new Rect(0, 0, width + pad * 2, height + pad * 2));
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)), null,
                new Rect(pad - 1, pad - 1, width + 2, height + 2));
            dc.DrawImage(shot, new Rect(pad, pad, width, height));
        }

        var preview = new RenderTargetBitmap(width + pad * 2, height + pad * 2, 96, 96, PixelFormats.Pbgra32);
        preview.Render(canvas);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(preview));

        Directory.CreateDirectory(@"C:\temp\shots");
        using var stream = File.Create($@"C:\temp\shots\{name}.png");
        encoder.Save(stream);
    }

    private static T? FindChild<T>(DependencyObject root, string name) where T : FrameworkElement
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed && typed.Name == name) return typed;
            var nested = FindChild<T>(child, name);
            if (nested is not null) return nested;
        }
        return null;
    }

    private static void CollectTextBlocks(DependencyObject root, List<System.Windows.Controls.TextBlock> found)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.TextBlock block) found.Add(block);
            CollectTextBlocks(child, found);
        }
    }

    private static void CollectScrollViewers(DependencyObject root, List<System.Windows.Controls.ScrollViewer> found)    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.ScrollViewer sv) found.Add(sv);
            CollectScrollViewers(child, found);
        }
    }

    /// <summary>自检：逐页确认内容区都能「划」着滚（触摸走原生 panning，鼠标走 ScrollPan）</summary>
    private async void RunScrollPanCheck()
    {
        Directory.CreateDirectory(@"C:\temp\shots");
        var log = new System.Text.StringBuilder();

        foreach (var name in new[] { "students", "honor", "rewards", "records", "settings" })
        {
            _viewModel.SelectedNav = name;
            await Dispatcher.Yield(DispatcherPriority.ContextIdle);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

            var all = new List<System.Windows.Controls.ScrollViewer>();
            CollectScrollViewers(this, all);

            var areas = all.Where(Services.ScrollPan.IsHooked).ToList();
            var others = all.Where(s => !Services.ScrollPan.IsHooked(s))
                            .Select(s => (s.TemplatedParent as FrameworkElement)?.GetType().Name ?? "page")
                            .Distinct();

            log.AppendLine($"{name,-9} 内容区={areas.Count} " +
                           $"已接管={areas.Count(s => s.PanningMode != System.Windows.Controls.PanningMode.None)} " +
                           $"可滚动={areas.Count(s => s.ScrollableHeight > 0)} " +
                           $"未接管=[{string.Join(",", others)}]");

            foreach (var s in areas)
                log.AppendLine($"   - {(string.IsNullOrEmpty(s.Name) ? "(匿名)" : s.Name)} " +
                               $"panning={s.PanningMode} extent={s.ExtentHeight:F0} " +
                               $"viewport={s.ViewportHeight:F0} scrollable={s.ScrollableHeight:F0}");
        }

        // 回学生页，真的拖一次内容：偏移量要跟着指针走，并且被夹在合法范围内
        // 自检库是临时目录，先塞满学生让列表真的能滚动（默认 demo 只有 9 人，一屏放得下）
        var extra = new List<Models.Student>();
        for (int i = 1; i <= 120; i++)
            extra.Add(new Models.Student
            {
                Name = $"滚动测试{i:00}",
                Gender = "男",
                GroupName = "第一小组",
                AvatarSeed = i
            });
        StudentRepository.AddRange(extra);
        _viewModel.Students.Refresh();

        foreach (var name in new[] { "students", "records", "settings" })
            await CheckDragAsync(name, log);

        // 验证「控件内部 ScrollViewer」这条路径：选择学生弹窗里的 ListBox 就是这种结构。
        // 用透明探针挂在主窗口里跑一遍，不弹任何新窗口。
        if (Content is System.Windows.Controls.Panel root)
        {
            var probe = new System.Windows.Controls.ListBox
            {
                Width = 240,
                Height = 220,
                Opacity = 0,
                IsHitTestVisible = false,
                ItemsSource = Enumerable.Range(1, 40).Select(i => $"探针学生{i}").ToList()
            };
            Services.ScrollPan.SetEnabled(probe, true);
            root.Children.Add(probe);
            probe.UpdateLayout();
            await Dispatcher.Yield(DispatcherPriority.Loaded);
            probe.UpdateLayout();

            var inner = new List<System.Windows.Controls.ScrollViewer>();
            CollectScrollViewers(probe, inner);
            log.AppendLine($"ListBox 路径: 内部ScrollViewer={inner.Count} " +
                           $"已接管={inner.Count(Services.ScrollPan.IsHooked)} " +
                           $"可滚动={inner.Count(s => s.ScrollableHeight > 0)}");

            root.Children.Remove(probe);
        }

        File.WriteAllText(@"C:\temp\shots\scrollpan.txt", log.ToString());
        Application.Current.Shutdown();
    }

    /// <summary>自检：切到某一页，往上划 100px、再往回划 60px，看偏移量对不对</summary>
    private async Task CheckDragAsync(string name, System.Text.StringBuilder log)
    {
        _viewModel.SelectedNav = name;
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

        var all = new List<System.Windows.Controls.ScrollViewer>();
        CollectScrollViewers(this, all);

        var sv = all.Where(Services.ScrollPan.IsHooked)
                    .OrderByDescending(s => s.ScrollableHeight)
                    .FirstOrDefault();
        if (sv is null)
        {
            log.AppendLine($"{name,-9} drag: 没有可滚动区域");
            return;
        }

        double before = sv.VerticalOffset;
        double up = Services.ScrollPan.SimulateDrag(sv, 600, 500);     // 往上划 100px
        double down = Services.ScrollPan.SimulateDrag(sv, 500, 560);   // 再往下划 60px

        log.AppendLine($"{name,-9} drag: scrollable={sv.ScrollableHeight:F0} " +
                       $"{before:F0} →上划100→ {up:F0} →下划60→ {down:F0} " +
                       $"方向正确={(up > before && down < up)}");
    }

    /// <summary>自检：听写页三个阶段（静音，不播放任何声音）</summary>
    private async Task CheckDictationAsync(string page)
    {
        Directory.CreateDirectory(@"C:\temp\shots");
        var log = new System.Text.StringBuilder();
        var vm = _viewModel.Dictation;

        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

        // 1) 选词页
        log.AppendLine($"books={vm.Books.Count} current={vm.SelectedBook?.Name} " +
                       $"units={vm.Units.Count} words={vm.TotalWordCount} selected={vm.SelectedWordCount}");
        log.AppendLine($"engine={vm.EngineText}");
        log.AppendLine($"hint={vm.EngineHint}");
        log.AppendLine($"nav={_viewModel.SelectedNav}");
        if (Content is System.Windows.Controls.Panel panel)
        {
            foreach (var border in panel.Children.OfType<System.Windows.Controls.Border>())
            {
                log.AppendLine($"  border row={System.Windows.Controls.Grid.GetRow(border)} " +
                               $"vis={border.Visibility} h={border.ActualHeight:F0}");
            }
        }

        // 核心移植校验：缩写读音、教材解析都还在工作
        log.AppendLine($"speak: US→{Services.Dictation.Pronunciation.ToSpeakable("US")} " +
                       $"WHO→{Services.Dictation.Pronunciation.ToSpeakable("WHO")} " +
                       $"Mr→{Services.Dictation.Pronunciation.ToSpeakable("Mr")} " +
                       $"read→{Services.Dictation.Pronunciation.ToSpeakable("read")}");

        SaveVisual(this, page == "dictation" ? "dictation" : "dictation_setup");

        if (page == "dictation")
        {
            Application.Current.Shutdown();
            return;
        }

        // 2) 只留第一个单元，免得一次合成几百个词
        vm.Mute = true;
        vm.Repeat = 2;
        vm.PauseSeconds = 8;
        foreach (var unit in vm.Units.Skip(1).ToList()) vm.ToggleUnitCommand.Execute(unit);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        log.AppendLine($"after unit filter: units_checked={vm.Units.Count(u => u.IsChecked)} " +
                       $"words={vm.TotalWordCount} selected={vm.SelectedWordCount}");

        await vm.StartDictationCommand.ExecuteAsync(null);
        await Task.Delay(600);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);

        log.AppendLine($"running={vm.IsRunning} position={vm.PositionText} " +
                       $"countdown={vm.CountdownLeft:F1} counting={vm.IsCounting} " +
                       $"ring={(vm.RingGeometry is null ? "null" : "ok")}");

        // 圆环几何自检：整圈必须正好是 (19,19) 起、262×262（圆心 150,150，和底圈同心）
        var fullRing = ViewModels.DictationViewModel.BuildRing(1).Bounds;
        var quarter = ViewModels.DictationViewModel.BuildRing(0.25).Bounds;
        log.AppendLine($"ring full={fullRing.X:F0},{fullRing.Y:F0} {fullRing.Width:F0}x{fullRing.Height:F0} " +
                       $"quarter={quarter.X:F0},{quarter.Y:F0} {quarter.Width:F0}x{quarter.Height:F0} " +
                       $"concentric={Math.Abs(fullRing.X + fullRing.Width / 2 - 150) < 1}");

        // 关键：听写中界面上不能出现单词（否则投影出去就露答案了）
        var blocks = new List<System.Windows.Controls.TextBlock>();
        CollectTextBlocks(this, blocks);
        var current = vm.DebugCurrentWord;
        var leaks = blocks
            .Where(b => b.IsVisible && !string.IsNullOrWhiteSpace(current)
                        && b.Text.Trim().Equals(current, StringComparison.OrdinalIgnoreCase))
            .ToList();
        log.AppendLine($"leak check: current={current} reallyVisibleTexts={blocks.Count(b => b.IsVisible)} " +
                       $"leaks={leaks.Count}");

        SaveVisual(this, page == "dictationrun" ? "dictationrun" : "dictation_run");

        await vm.NextCommand.ExecuteAsync(null);
        await Task.Delay(300);
        log.AppendLine($"after next: position={vm.PositionText}");

        if (page == "dictationrun")
        {
            Application.Current.Shutdown();
            return;
        }

        // 3) 回顾页
        vm.FinishCommand.Execute(null);
        await Dispatcher.Yield(DispatcherPriority.ContextIdle);
        log.AppendLine($"review={vm.IsReview} rows={vm.ReviewWords.Count} summary={vm.SummaryText}");
        log.AppendLine($"first row={vm.ReviewWords.FirstOrDefault()?.Word} / " +
                       $"{vm.ReviewWords.FirstOrDefault()?.Chinese}");

        var paths = Services.Dictation.DictationPaths.Discover();
        var wavs = Directory.Exists(paths.CacheDir)
            ? Directory.GetFiles(paths.CacheDir, "*.wav", SearchOption.AllDirectories)
            : Array.Empty<string>();
        var totalKb = wavs.Sum(f => new FileInfo(f).Length) / 1024;
        log.AppendLine($"cache files={wavs.Length} total={totalKb}KB at {paths.CacheDir}");

        SaveVisual(this, "dictationreview");
        File.WriteAllText(@"C:\temp\shots\dictation.txt", log.ToString());
        Application.Current.Shutdown();
    }

    /// <summary>自检：悬浮球的开关行为 + 「第二个进程双击」的广播唤醒</summary>
    private async Task CheckBallToggleAsync()
    {
        Directory.CreateDirectory(@"C:\temp\shots");
        var sb = new System.Text.StringBuilder();

        ShellIntegration.Install(this);
        sb.AppendLine($"start: visible={IsVisible} state={WindowState} " +
                      $"mainVisible={ShellIntegration.IsMainVisible}");

        ShellIntegration.ToggleMain();          // 窗口开着 → 应该收起来
        await Task.Delay(250);
        sb.AppendLine($"toggle1: visible={IsVisible} " +
                      $"mainVisible={ShellIntegration.IsMainVisible} " +
                      $"hiddenToTray={ShellIntegration.IsHiddenToTray}");

        ShellIntegration.ToggleMain();          // 窗口关着 → 应该打开
        await Task.Delay(250);
        sb.AppendLine($"toggle2: visible={IsVisible} state={WindowState} " +
                      $"mainVisible={ShellIntegration.IsMainVisible}");

        // 最小化时点悬浮球应当是"打开"，而不是"再收一次"
        WindowState = WindowState.Minimized;
        await Task.Delay(250);
        sb.AppendLine($"minimized: mainVisible={ShellIntegration.IsMainVisible}");
        ShellIntegration.ToggleMain();
        await Task.Delay(250);
        sb.AppendLine($"toggle3: visible={IsVisible} state={WindowState} " +
                      $"mainVisible={ShellIntegration.IsMainVisible}");

        // 模拟"用户又双击了一次 exe"：广播唤醒消息，藏起来的窗口要自己回来
        ShellIntegration.HideMain();
        await Task.Delay(250);
        sb.AppendLine($"hidden: visible={IsVisible} mainVisible={ShellIntegration.IsMainVisible}");
        SingleInstance.NotifyExistingInstance();
        await Task.Delay(500);
        sb.AppendLine($"after broadcast: visible={IsVisible} " +
                      $"mainVisible={ShellIntegration.IsMainVisible}");

        var ball = Application.Current.Windows.OfType<Views.FloatingBallWindow>().FirstOrDefault();
        sb.AppendLine(ball is null ? "ball missing" : $"ball visible={ball.IsVisible}");

        File.WriteAllText(@"C:\temp\shots\balltoggle.txt", sb.ToString());
        SaveVisual(this, "balltoggle");
        Application.Current.Shutdown();
    }

    /// <summary>把可视化树里所有指定名字的元素收集起来（同名元素会出现在模板里多份）</summary>
    private static void CollectByName(DependencyObject root, string name, List<FrameworkElement> found)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement fe && fe.Name == name) found.Add(fe);
            CollectByName(child, name, found);
        }
    }

    private static System.Windows.Controls.TextBox? FindTextBox(DependencyObject root, string name)    {
        if (root is System.Windows.Controls.TextBox tb && tb.Name == name) return tb;

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var found = FindTextBox(VisualTreeHelper.GetChild(root, i), name);
            if (found is not null) return found;
        }
        return null;
    }

    private static System.Windows.Controls.ScrollViewer? FindScrollViewer(DependencyObject root)
    {
        if (root is System.Windows.Controls.ScrollViewer sv) return sv;

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var found = FindScrollViewer(VisualTreeHelper.GetChild(root, i));
            if (found is not null) return found;
        }
        return null;
    }

    private void SaveVisual(FrameworkElement element, string name)
    {
        element.UpdateLayout();

        var width = (int)Math.Max(element.ActualWidth, 200);
        var height = (int)Math.Max(element.ActualHeight, 200);

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(@"C:\temp\shots");
        using var stream = File.Create($@"C:\temp\shots\{name}.png");
        encoder.Save(stream);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(CancelEventArgs e)
    {
        // 截图自检、或已经在退出流程里：正常关闭
        if (App.ExitRequested || App.IsDiagnostics)
        {
            base.OnClosing(e);
            return;
        }

        // 关闭按钮 / Alt+F4：默认不退出，藏到后台，悬浮球与托盘图标继续留着
        e.Cancel = true;
        if (AppConfig.Current.CloseToTray) ShellIntegration.HideMain();
        else App.ExitApp();
    }
}

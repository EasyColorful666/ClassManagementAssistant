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
                        StudentNo = "99",
                        GroupName = "第五小组",
                        Gender = "女",
                        AvatarSeed = 5,
                        CreatedAt = DateTime.Now,
                        InitPlus = 12,
                        InitMinus = 3
                    };

                    var newId = StudentRepository.Add(demo);
                    var points = ScoreRepository.GetPointStats();
                    var (plus, minus) = points.TryGetValue(newId, out var p) ? p : (0, 0);
                    var records = ScoreRepository.GetRecords(studentId: newId);
                    var total = StudentRepository.GetAll().FirstOrDefault(x => x.Id == newId)?.TotalScore ?? 0;

                    var sb = new System.Text.StringBuilder();
                    sb.AppendLine($"newId={newId} totalScore={total} plus={plus} minus={minus}");
                    foreach (var r in records)
                        sb.AppendLine($"record: {r.Category} {r.RuleName} {r.Delta} {r.Remark}");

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

                Window? dialog = page switch
                {
                    "wizard" => BuildWizardShot(),
                    "timer" => new Views.Dialogs.TimerWindow(),
                    "score" => new Views.Dialogs.ScorePanelWindow(
                        new ScorePanelViewModel(_viewModel.Students.Students.Take(2).ToList())),
                    "seat" => new Views.Dialogs.SeatMapWindow(StudentRepository.GetAll()),
                    "random" => new Views.Dialogs.RandomPickWindow(StudentRepository.GetAll()),
                    "editor" => new Views.Dialogs.StudentEditorWindow(StudentRepository.GetAll().FirstOrDefault()),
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

                var nav = page switch
                {
                    "search" or "surname" or "surnamepick" or "toast" => "students",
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

            // 首次使用：弹出设置向导
            Dispatcher.BeginInvoke(() =>
            {
                if (!Dialogs.ShouldShowWizard()) return;
                if (Dialogs.ShowWizard()) _viewModel.ReloadAfterSetup();
            }, DispatcherPriority.ApplicationIdle);
        };
    }

    private Views.Dialogs.SetupWizardWindow BuildWizardShot()
    {
        AppConfig.Save(c => c.FirstRunDone = false);
        return new Views.Dialogs.SetupWizardWindow();
    }

    private static System.Windows.Controls.TextBox? FindTextBox(DependencyObject root, string name)
    {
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
}

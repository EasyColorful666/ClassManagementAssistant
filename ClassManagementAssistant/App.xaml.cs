using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant;

public partial class App : Application
{
    /// <summary>带 --shot 参数运行：只截图自检，结束时直接退出，不走托盘逻辑</summary>
    public static bool IsDiagnostics { get; private set; }

    /// <summary>是否已确定要退出（决定主窗口的关闭是"藏起来"还是"真关"）</summary>
    public static bool ExitRequested { get; private set; }

    /// <summary>
    /// 兜底：程序在很早期就崩掉时（例如只拷了 exe、缺 WPF 的原生渲染库），
    /// 双击运行的表现是"毫无反应"。这里把原因落到日志里并弹一次提示，别让人猜。
    /// </summary>
    static App()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            ReportFatal(args.ExceptionObject as Exception);
    }

    private static void ReportFatal(Exception? ex)
    {
        if (ex is null) return;

        var logPath = TryWriteLog("startup-error.log",
            $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}");

        try
        {
            MessageBox.Show(
                $"程序启动失败：\n{ex.Message}\n\n" +
                $"详细信息已写入：\n{logPath ?? "（两个位置都写不进去，可能是权限或磁盘满了）"}",
                "班级管理助手 · 启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch
        {
            // 连对话框都弹不出来就算了
        }
    }

    /// <summary>
    /// 日志先写数据目录，那里写不进去（漫游配置异常、权限不足、磁盘满）就退回到 exe 旁边。
    /// 别的电脑上"双击没反应"时，能不能留下一个文件就是排查的全部线索，不能只押一个位置。
    /// </summary>
    private static string? TryWriteLog(string fileName, string text, bool append = true)
    {
        foreach (var dir in new[] { Db.DataFolder, AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;

            try
            {
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, fileName);
                if (append) File.AppendAllText(path, text);
                else File.WriteAllText(path, text);
                return path;
            }
            catch
            {
                // 换下一个位置再试
            }
        }

        return null;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // 每次启动留一份环境快照：换电脑排查"双击没反应"时，这个文件能说清是哪个系统、多少位
        WriteStartupLog();

        // 截图自检、生成图标、单实例自检这些工具参数不参与单实例限制，
        // 否则开着程序就没法跑自检了
        IsDiagnostics = e.Args.Any(a => a.StartsWith("--shot", StringComparison.OrdinalIgnoreCase));
        var isUtilityRun = IsDiagnostics
                           || e.Args.Any(a => a.Equals("--iconcheck", StringComparison.OrdinalIgnoreCase)
                                              || a.StartsWith("--writeicon", StringComparison.OrdinalIgnoreCase)
                                              || a.StartsWith("--singlecheck", StringComparison.OrdinalIgnoreCase)
                                              || a.StartsWith("--audiocheck", StringComparison.OrdinalIgnoreCase)
                                              || a.StartsWith("--updatecheck", StringComparison.OrdinalIgnoreCase));

        // 只允许一个实例：第二次双击时把已有窗口唤出来，然后自己安静退出
        if (!isUtilityRun && !SingleInstance.TryAcquire())
        {
            SingleInstance.NotifyExistingInstance();
            Shutdown(0);
            return;
        }

        // 自检用：单独验证单实例守卫（不弹窗口，--singlecheck:hold 会占住名额几秒）
        var singleArg = e.Args.FirstOrDefault(a =>
            a.StartsWith("--singlecheck", StringComparison.OrdinalIgnoreCase));
        if (singleArg is not null)
        {
            var hold = singleArg.Contains(":hold", StringComparison.OrdinalIgnoreCase);
            var acquired = SingleInstance.TryAcquire();
            if (!acquired) SingleInstance.NotifyExistingInstance();

            try
            {
                Directory.CreateDirectory(Db.DataFolder);
                File.AppendAllText(Path.Combine(Db.DataFolder, "singlecheck.log"),
                    $"[{DateTime.Now:HH:mm:ss}] pid={Environment.ProcessId} hold={hold} acquired={acquired}{Environment.NewLine}");
            }
            catch
            {
                // 日志写不了不影响结论
            }

            if (acquired && hold) Thread.Sleep(5000);
            Shutdown(0);
            return;
        }

        // 自检用：听写音频后处理（真实合成但不播放，不出声）
        if (e.Args.Any(a => a.Equals("--audiocheck", StringComparison.OrdinalIgnoreCase)))
        {
            var text = Services.Dictation.AudioCheck.Run();
            try
            {
                Directory.CreateDirectory(@"C:\temp\shots");
                File.WriteAllText(@"C:\temp\shots\audiocheck.txt", text);
            }
            catch
            {
                // 写不了就只留在内存里
            }

            try
            {
                Directory.CreateDirectory(Db.DataFolder);
                File.WriteAllText(Path.Combine(Db.DataFolder, "audiocheck.txt"), text);
            }
            catch
            {
                // 同上
            }

            Shutdown(0);
            return;
        }

        // 自检用：检查更新（--updatecheck 或 --updatecheck:<接口地址>），不弹窗口，只写结果文件
        var updateArg = e.Args.FirstOrDefault(a =>
            a.StartsWith("--updatecheck", StringComparison.OrdinalIgnoreCase));
        if (updateArg is not null)
        {
            var sb = new System.Text.StringBuilder();
            try
            {
                AppConfig.Load();
            }
            catch
            {
                // 配置读不到也能查
            }

            var colon = updateArg.IndexOf(':');
            var endpoint = colon >= 0 ? updateArg[(colon + 1)..] : null;
            sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] updatecheck current=v{UpdateService.CurrentVersionText}");
            sb.AppendLine($"endpoint={endpoint ?? UpdateService.ResolveEndpoint()}");
            try
            {
                var info = UpdateService.FetchLatestAsync(endpoint).GetAwaiter().GetResult();
                sb.AppendLine($"latest=v{info.Version} tag={info.Tag} source={info.Source}");
                sb.AppendLine($"newer={UpdateService.IsNewerThanCurrent(info.Version)}");
                sb.AppendLine($"downloadUrl={UpdateService.PickDownloadUrl(info)}");
                sb.AppendLine($"64bitAsset={UpdateService.PickDownloadUrl(info, true)}");
                sb.AppendLine($"32bitAsset={UpdateService.PickDownloadUrl(info, false)}");
                sb.AppendLine($"htmlUrl={info.HtmlUrl}");
                sb.AppendLine($"notes={info.Notes.Replace("\r", " ").Replace("\n", " ")}");
                foreach (var a in info.Assets)
                    sb.AppendLine($"  asset arch={a.Arch} name={a.Name} size={a.Size} url={a.Url}");
            }
            catch (Exception ex)
            {
                sb.AppendLine($"ERROR {ex.GetType().Name}: {ex.Message}");
            }

            var text = sb.ToString();
            try
            {
                Directory.CreateDirectory(@"C:\temp\shots");
                File.WriteAllText(@"C:\temp\shots\updatecheck.txt", text);
            }
            catch
            {
                // 忽略
            }

            try
            {
                Directory.CreateDirectory(Db.DataFolder);
                File.WriteAllText(Path.Combine(Db.DataFolder, "updatecheck.txt"), text);
            }
            catch
            {
                // 忽略
            }

            Shutdown(0);
            return;
        }

        // 自检用：把 exe 自带的图标抽出来看看
        if (e.Args.Any(a => a.Equals("--iconcheck", StringComparison.OrdinalIgnoreCase)))
        {
            var exePath = Environment.ProcessPath ?? "unknown";
            System.IO.Directory.CreateDirectory(@"C://temp//shots");

            using var extracted = System.Drawing.Icon.ExtractAssociatedIcon(exePath);
            using var bitmap = extracted!.ToBitmap();
            bitmap.Save(@"C://temp//shots//exeicon.png", System.Drawing.Imaging.ImageFormat.Png);

            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"exe={exePath}");
            sb.AppendLine($"exeIcon={extracted.Width}x{extracted.Height}");

            // 顺带确认随程序打包的 ico 资源能读到，并看看里面有哪些尺寸
            var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/app.ico"),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            sb.AppendLine("frames=" + string.Join(",", decoder.Frames.Select(f => $"{f.PixelWidth}x{f.PixelHeight}")));

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(decoder.Frames[^1]));
            using (var output = System.IO.File.Create(@"C://temp//shots//ico128.png"))
                encoder.Save(output);

            System.IO.File.WriteAllText(@"C://temp//shots//exeicon.txt", sb.ToString());
            Shutdown(0);
            return;
        }

        // 生成工程里的多尺寸图标文件：ClassManagementAssistant.exe --writeicon:Assets\app.ico
        var iconArg = e.Args.FirstOrDefault(a => a.StartsWith("--writeicon", StringComparison.OrdinalIgnoreCase));
        if (iconArg is not null)
        {
            var target = iconArg.Contains(':') ? iconArg[(iconArg.IndexOf(':') + 1)..] : "app.ico";
            AppIcon.WriteIcoFile(target);
            Shutdown(0);
            return;
        }

        // 中文文化 + 统一语言，避免日期/数字格式错乱
        var culture = new CultureInfo("zh-CN");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        // 所有窗口统一带上图标（含后续新增的对话框），图标取 ico 里最大那一帧，缩放后依然清晰
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler(ApplyWindowIcon));

        DispatcherUnhandledException += OnUnhandled;
        SessionEnding += OnSessionEnding;

        // 配置与数据库在启动时都要就绪：StartupUri 的窗口在 base.OnStartup 中创建并触发 Loaded
        try
        {
            AppConfig.Load();    // 配置先行：会顺带完成旧库 Setting 表的迁移
            Db.Initialize();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"本地数据初始化失败：\n{ex.Message}\n\n数据目录：{Db.DataFolder}",
                "启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(-1);
            return;
        }

        base.OnStartup(e);
    }

    /// <summary>
    /// 每次启动覆盖写一份环境快照到数据目录。
    /// 在别人电脑上"双击没反应"时，只要这个文件存在，就说明程序进到了托管代码；
    /// 文件里的系统版本 / 位数也能直接判断是不是系统太老、位数不匹配。
    /// </summary>
    private static void WriteStartupLog()
    {
        try
        {
            var version = typeof(App).Assembly.GetName().Version?.ToString(3) ?? "?";
            var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
            var os = Environment.OSVersion.Version;

            var log = new System.Text.StringBuilder();
            log.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] 班级管理助手 v{version}");
            log.AppendLine($"系统：{Environment.OSVersion.VersionString}");
            log.AppendLine($"系统版本号：{os.Major}.{os.Minor}.{os.Build}");
            log.AppendLine($"系统位数：{(Environment.Is64BitOperatingSystem ? 64 : 32)} 位");
            log.AppendLine($"进程位数：{(Environment.Is64BitProcess ? 64 : 32)} 位");
            log.AppendLine($"程序位置：{Environment.ProcessPath ?? "?"}");
            log.AppendLine($"运行目录：{AppContext.BaseDirectory}");
            log.AppendLine($"数据目录：{Db.DataFolder}");
            log.AppendLine($"启动参数：{(args.Length == 0 ? "（无）" : string.Join(' ', args))}");

            TryWriteLog("startup.log", log.ToString(), append: false);
        }
        catch
        {
            // 日志写不了不影响启动
        }
    }

    private static void ApplyWindowIcon(object sender, RoutedEventArgs e)
    {
        if (sender is not Window window || window.Icon is not null) return;

        try
        {
            var decoder = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/app.ico"),
                BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            // ico 里的帧顺序不固定，按像素宽度取最大的一帧，缩放下来最清晰
            window.Icon = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
        }
        catch
        {
            // 图标缺失不影响功能，忽略
        }
    }

    /// <summary>真正退出程序：主窗口关闭不再被拦截，同时收掉托盘与悬浮球</summary>
    public static void ExitApp()
    {
        if (ExitRequested) return;

        ExitRequested = true;
        ShellIntegration.Teardown();

        if (Current is not null) Current.Shutdown();
        else Environment.Exit(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // 兜底：不管从哪条路径退出，都别在托盘里留下"僵尸图标"
        ShellIntegration.Teardown();
        base.OnExit(e);
    }

    private static void OnSessionEnding(object sender, SessionEndingCancelEventArgs e)
    {
        // 关机 / 注销：让托盘图标干净消失，别在通知区域留个点到才消失的残影
        ExitRequested = true;
        ShellIntegration.Teardown();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"发生未处理的错误：\n{e.Exception.Message}", "出错了",
            MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}

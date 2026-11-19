using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // 中文文化 + 统一语言，避免日期/数字格式错乱
        var culture = new CultureInfo("zh-CN");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        DispatcherUnhandledException += OnUnhandled;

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

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"发生未处理的错误：\n{e.Exception.Message}", "出错了",
            MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }
}

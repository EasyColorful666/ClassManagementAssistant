using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClassManagementAssistant.ViewModels;

namespace ClassManagementAssistant.Views;

/// <summary>
/// 听写页。键盘快捷键跟原版控制台保持一致：回车/空格 = 下一个，R = 重听，B = 上一个，Esc = 结束。
/// 注意：听写过程中界面上**不显示单词**，答案统一在结束后的回顾页出现。
/// </summary>
public partial class DictationPage : UserControl
{
    public DictationPage()
    {
        InitializeComponent();
        Loaded += (_, _) => Focus();
    }

    private DictationViewModel? Vm => DataContext as DictationViewModel;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var vm = Vm;
        if (vm is null || !vm.IsRunning)
        {
            base.OnPreviewKeyDown(e);
            return;
        }

        switch (e.Key)
        {
            case Key.Enter:
            case Key.Space:
                vm.NextCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.R:
                vm.RepeatWordCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.B:
                vm.PreviousCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.FinishCommand.Execute(null);
                e.Handled = true;
                break;
            default:
                base.OnPreviewKeyDown(e);
                break;
        }
    }
}

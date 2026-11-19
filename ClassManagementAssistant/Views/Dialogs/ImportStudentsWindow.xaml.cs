using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class ImportStudentsWindow : Window
{
    public List<Student> Result { get; } = new();

    public ImportStudentsWindow()
    {
        InitializeComponent();

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        Loaded += (_, _) => InputBox.Focus();
    }

    private void OnTextChanged(object sender, TextChangedEventArgs e) => Reparse();

    private void OnDefaultChanged(object sender, TextChangedEventArgs e) => Reparse();

    private void Reparse()
    {
        // XAML 初始化过程中控件还没全部创建完，先跳过
        if (InputBox is null) return;

        Result.Clear();
        Result.AddRange(StudentListParser.Parse(
            InputBox.Text,
            StudentListParser.ParseNonNegative(DefaultPlusBox?.Text),
            StudentListParser.ParseNonNegative(DefaultMinusBox?.Text)));

        if (Result.Count == 0)
        {
            CountText.Text = "还没有输入内容";
            return;
        }

        var withScore = Result.Count(s => s.InitPlus > 0 || s.InitMinus > 0);
        CountText.Text = withScore == 0
            ? $"将导入 {Result.Count} 名学生"
            : $"将导入 {Result.Count} 名学生，其中 {withScore} 人带初始积分";
    }

    private void OnFillSample(object sender, RoutedEventArgs e)
    {
        InputBox.Text =
            "张小明,01,第一小组,+12,-3\n" +
            "李小红,02,第一小组,+8,-1\n" +
            "王小刚,03,第二小组,+15,-5\n" +
            "赵小美,04,第二小组,+6,-2";
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        if (Result.Count == 0)
        {
            MessageWindow.Show(this, "请先粘贴或输入学生名单（每行一个）。", "没有可导入的内容");
            return;
        }

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}

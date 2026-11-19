using System.Windows;
using System.Windows.Controls;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class SetupWizardWindow : Window
{
    private int _step = 1;

    public SetupWizardWindow()
    {
        InitializeComponent();

        ClassNameBox.Text = AppConfig.Current.ClassName;
        TeacherBox.Text = AppConfig.Current.TeacherName;

        Loaded += (_, _) =>
        {
            ClassNameBox.Focus();
            ClassNameBox.SelectAll();
        };
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        switch (_step)
        {
            case 1:
                if (string.IsNullOrWhiteSpace(ClassNameBox.Text))
                {
                    MessageWindow.Show(this, "先给班级起个名字吧，比如「三年二班」。", "还差一点");
                    ClassNameBox.Focus();
                    return;
                }
                GoToStep(2);
                break;
            case 2:
                SummaryClass.Text = ClassNameBox.Text.Trim();
                SummaryCount.Text = ParseStudents().Count.ToString();
                GoToStep(3);
                break;
            default:
                Save();
                DialogResult = true;
                break;
        }
    }

    private void OnBack(object sender, RoutedEventArgs e)
    {
        if (_step > 1) GoToStep(_step - 1);
    }

    private void GoToStep(int step)
    {
        _step = step;

        Step1Panel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;

        BackButton.Visibility = step > 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.Content = step == 3 ? "开始使用" : "下一步";
        SkipButton.Visibility = step == 3 ? Visibility.Collapsed : Visibility.Visible;

        var (title, hint) = step switch
        {
            1 => ("欢迎使用班级管理助手", "先给班级起个名字，30 秒完成初始化"),
            2 => ("添加学生", "把名单粘贴进来，之后也能随时批量导入"),
            _ => ("准备完成", "确认信息后就可以开始记录积分了")
        };

        StepTitle.Text = title;
        StepHint.Text = hint;

        UpdateDots();
    }

    private void UpdateDots()
    {
        var dots = new[] { Dot1, Dot2, Dot3 };
        var texts = new TextBlock?[] { null, Dot2Text, Dot3Text };

        var activeBrush = (System.Windows.Media.Brush)FindResource("Brush.Primary");
        var idleBrush = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(0xEF, 0xF2, 0xF7));
        var idleText = new System.Windows.Media.SolidColorBrush(
            System.Windows.Media.Color.FromRgb(0x98, 0xA0, 0xAE));

        for (var i = 0; i < 3; i++)
        {
            var active = i + 1 <= _step;
            dots[i].Background = active ? activeBrush : idleBrush;

            if (texts[i] is not null)
                texts[i]!.Foreground = active ? System.Windows.Media.Brushes.White : idleText;
        }

        Line1.Background = _step >= 2 ? activeBrush : idleBrush;
        Line2.Background = _step >= 3 ? activeBrush : idleBrush;
    }

    private void OnStudentsChanged(object sender, TextChangedEventArgs e)
    {
        var count = ParseStudents().Count;
        StudentCountText.Text = count == 0 ? "还没有输入学生" : $"将添加 {count} 名学生";
    }

    private void OnFillSample(object sender, RoutedEventArgs e)
    {
        StudentsBox.Text = string.Join(Environment.NewLine,
            "张小明 01 第一小组 +12 -3",
            "李小红 02 第一小组 +8 -1",
            "王小刚 03 第二小组 +15 -5",
            "赵小美 04 第二小组 +6 -2",
            "陈小乐 05 第三小组 +10 -4");
    }

    private List<Student> ParseStudents() => StudentListParser.Parse(StudentsBox.Text);

    private void Save()
    {
        AppConfig.Save(c =>
        {
            c.ClassName = string.IsNullOrWhiteSpace(ClassNameBox.Text) ? "我的班级" : ClassNameBox.Text.Trim();
            c.TeacherName = string.IsNullOrWhiteSpace(TeacherBox.Text) ? "班主任" : TeacherBox.Text.Trim();
        });

        var students = ParseStudents();
        if (students.Count > 0) StudentRepository.AddRange(students);

        AppConfig.Save(c => c.FirstRunDone = true);
    }

    private void OnSkip(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ClassNameBox.Text)) ClassNameBox.Text = "我的班级";
        Save();
        DialogResult = true;
    }
}

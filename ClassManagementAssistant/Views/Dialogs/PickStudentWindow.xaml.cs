using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClassManagementAssistant.ViewModels;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class PickStudentWindow : Window
{
    private readonly List<StudentCardViewModel> _all;

    public StudentCardViewModel? Selected { get; private set; }

    public PickStudentWindow(List<StudentCardViewModel> students, string rewardName, int cost)
    {
        InitializeComponent();
        _all = students;

        SubText.Text = $"「{rewardName}」需要 {cost} 积分 · 下列学生积分充足";
        StudentList.ItemsSource = _all;

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        Loaded += (_, _) =>
        {
            if (_all.Count > 0) StudentList.SelectedIndex = 0;
            SearchBox.Focus();
        };
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        var keyword = SearchBox.Text.Trim();
        if (string.IsNullOrEmpty(keyword))
        {
            StudentList.ItemsSource = _all;
            return;
        }

        StudentList.ItemsSource = _all
            .Where(s => s.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                        || s.StudentNo.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (StudentList.SelectedItem is StudentCardViewModel) Confirm();
    }

    private void OnConfirm(object sender, RoutedEventArgs e) => Confirm();

    private void Confirm()
    {
        if (StudentList.SelectedItem is not StudentCardViewModel student)
        {
            MessageWindow.Show(this, "请先选择一名学生。", "还没有选择");
            return;
        }

        Selected = student;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}

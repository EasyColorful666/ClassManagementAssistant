using System.Windows;
using System.Windows.Input;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class EditClassWindow : Window
{
    public EditClassWindow()
    {
        InitializeComponent();

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        ClassNameBox.Text = AppConfig.Current.ClassName;
        TeacherBox.Text = AppConfig.Current.TeacherName;

        Loaded += (_, _) =>
        {
            ClassNameBox.Focus();
            ClassNameBox.SelectAll();
        };
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var name = ClassNameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageWindow.Show(this, "班级名称不能为空。", "还差一点");
            return;
        }

        AppConfig.Save(c =>
        {
            c.ClassName = name;
            c.TeacherName = string.IsNullOrWhiteSpace(TeacherBox.Text) ? "班主任" : TeacherBox.Text.Trim();
        });

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    public static bool ShowEditor(Window? owner)
    {
        var window = new EditClassWindow();
        if (owner is { IsVisible: true }) window.Owner = owner;
        return window.ShowDialog() == true;
    }
}

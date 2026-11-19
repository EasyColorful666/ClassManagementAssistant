using System.Windows;
using System.Windows.Input;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class MessageWindow : Window
{
    public MessageWindow()
    {
        InitializeComponent();
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };
    }

    /// <summary>显示提示 / 确认框，返回是否点了确定</summary>
    public static bool Show(Window? owner, string message, string title = "提示", bool confirm = false,
        string okText = "确定", string cancelText = "取消")
    {
        var window = new MessageWindow();
        window.TitleText.Text = title;
        window.MessageText.Text = message;
        window.OkButton.Content = okText;
        window.CancelButton.Content = cancelText;
        window.CancelButton.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;
        window.CloseButton.Visibility = confirm ? Visibility.Visible : Visibility.Collapsed;

        if (owner is { IsVisible: true })
            window.Owner = owner;
        else
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        return window.ShowDialog() == true;
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}

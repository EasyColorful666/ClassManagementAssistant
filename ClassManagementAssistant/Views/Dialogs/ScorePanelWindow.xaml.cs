using System.Windows;
using System.Windows.Input;
using ClassManagementAssistant.ViewModels;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class ScorePanelWindow : Window
{
    public ScorePanelWindow(ScorePanelViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}

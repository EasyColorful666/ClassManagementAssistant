using System.Windows;
using System.Windows.Controls;
using ClassManagementAssistant.ViewModels;

namespace ClassManagementAssistant.Views;

public partial class StudentsPage : UserControl
{
    private StudentsViewModel? _viewModel;

    public StudentsPage()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is not StudentsViewModel vm || ReferenceEquals(vm, _viewModel)) return;

        if (_viewModel is not null) _viewModel.SearchFocusRequested -= FocusSearch;
        _viewModel = vm;
        _viewModel.SearchFocusRequested += FocusSearch;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_viewModel is null) return;
        _viewModel.SearchFocusRequested -= FocusSearch;
        _viewModel = null;
    }

    private void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}

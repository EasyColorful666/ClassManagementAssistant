using System.Windows;
using System.Windows.Input;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant.Views.Dialogs;

public class SeatGroupBlock
{
    public string Name { get; init; } = string.Empty;
    public List<SeatItem> Students { get; init; } = new();
}

public class SeatItem
{
    public string Name { get; init; } = string.Empty;
    public string Initial { get; init; } = "?";
    public System.Windows.Media.Brush AvatarBrush { get; init; } = System.Windows.Media.Brushes.Gray;
    public int Score { get; init; }
}

public partial class SeatMapWindow : Window
{
    public SeatMapWindow(List<Student> students)
    {
        InitializeComponent();

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        var blocks = students
            .GroupBy(s => string.IsNullOrWhiteSpace(s.GroupName) ? "未分组" : s.GroupName.Trim())
            .OrderBy(g => g.Key == "未分组" ? "zzz" : g.Key, StringComparer.CurrentCulture)
            .Select(g => new SeatGroupBlock
            {
                Name = g.Key,
                Students = g.OrderByDescending(s => s.TotalScore)
                    .Select(s => new SeatItem
                    {
                        Name = s.Name,
                        Initial = AvatarPalette.InitialOf(s.Name),
                        AvatarBrush = AvatarPalette.Get(s.AvatarSeed),
                        Score = s.TotalScore
                    })
                    .ToList()
            })
            .ToList();

        GroupList.ItemsSource = blocks;
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}

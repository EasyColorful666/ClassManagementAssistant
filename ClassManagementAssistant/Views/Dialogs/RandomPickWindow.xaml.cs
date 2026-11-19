using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class RandomPickWindow : Window
{
    private readonly List<Student> _students;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(70) };
    private readonly Random _random = new();
    private int _tick;
    private bool _running;

    public RandomPickWindow(List<Student> students)
    {
        InitializeComponent();
        _students = students;

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        _timer.Tick += OnTick;
    }

    private void OnPick(object sender, RoutedEventArgs e)
    {
        if (_running) return;

        _running = true;
        _tick = 0;
        PickButton.IsEnabled = false;
        HintText.Text = "抽取中…";
        NameText.Text = "…";
        _timer.Start();
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _tick++;

        var student = _students[_random.Next(_students.Count)];
        SetAvatar(student);
        NameText.Text = student.Name;

        if (_tick < 22) return;

        _timer.Stop();
        _running = false;
        PickButton.IsEnabled = true;

        var picked = _students[_random.Next(_students.Count)];
        SetAvatar(picked);
        NameText.Text = picked.Name;
        HintText.Text = string.IsNullOrWhiteSpace(picked.GroupName) ? "就是你了！" : $"{picked.GroupName} · 就是你了！";
        PickButton.Content = "再来一次";

        PopIn();
    }

    private void SetAvatar(Student student)
    {
        AvatarCircle.Fill = AvatarPalette.Get(student.AvatarSeed);
        InitialText.Foreground = Brushes.White;
        InitialText.Text = AvatarPalette.InitialOf(student.Name);
    }

    private void PopIn()
    {
        var pop = new DoubleAnimation(0.75, 1, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new BackEase { Amplitude = 0.6, EasingMode = EasingMode.EaseOut }
        };
        AvatarScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        AvatarScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);

        NameText.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#4A90E2"));
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}

using System.Globalization;
using System.Windows;
using System.Windows.Input;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class StudentEditorWindow : Window
{
    private readonly long _id;
    private int _seed;

    public Student? Result { get; private set; }

    public StudentEditorWindow(Student? student)
    {
        InitializeComponent();

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        NameBox.TextChanged += (_, _) => UpdatePreview();

        if (student is null)
        {
            TitleText.Text = "添加学生";
            _id = 0;
            _seed = AvatarPalette.RandomSeed();
            InitScorePanel.Visibility = Visibility.Visible;
            CurrentScoreBox.Visibility = Visibility.Collapsed;
        }
        else
        {
            TitleText.Text = "编辑学生";
            _id = student.Id;
            _seed = student.AvatarSeed;
            NameBox.Text = student.Name;
            NoBox.Text = student.StudentNo;
            GroupBox.Text = student.GroupName;
            MaleRadio.IsChecked = student.Gender != "女";
            FemaleRadio.IsChecked = student.Gender == "女";

            // 积分只能在新增时预设；编辑时展示当前累计，避免误以为能直接改写
            InitScorePanel.Visibility = Visibility.Collapsed;
            CurrentScoreBox.Visibility = Visibility.Visible;
            CurrentScoreText.Text = BuildScoreText(student);
        }

        UpdatePreview();
        Loaded += (_, _) => NameBox.Focus();
    }

    private void UpdatePreview()
    {
        AvatarPreview.Background = AvatarPalette.Get(_seed);
        var name = NameBox.Text.Trim();
        AvatarInitial.Text = string.IsNullOrEmpty(name) ? "新" : name[..1];
    }

    private void OnChangeColor(object sender, RoutedEventArgs e)
    {
        _seed = (_seed + 1) % AvatarPalette.Count;
        UpdatePreview();
    }

    private static string BuildScoreText(Student student)
    {
        var stats = ScoreRepository.GetPointStats();
        var (plus, minus) = stats.TryGetValue(student.Id, out var p) ? p : (0, 0);
        return $"当前累计：加分 +{plus}　扣分 -{minus}　总分 {student.TotalScore}";
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            NameBox.Focus();
            MessageWindow.Show(this, "请先填写学生姓名。", "还差一点", confirm: false);
            return;
        }

        var isNew = _id == 0;
        var initPlus = isNew ? ParseNonNegative(InitPlusBox.Text) : 0;
        var initMinus = isNew ? ParseNonNegative(InitMinusBox.Text) : 0;

        Result = new Student
        {
            Id = _id,
            Name = name,
            StudentNo = NoBox.Text.Trim(),
            GroupName = GroupBox.Text.Trim(),
            Gender = FemaleRadio.IsChecked == true ? "女" : "男",
            AvatarSeed = _seed,
            CreatedAt = DateTime.Now,
            InitPlus = initPlus,
            InitMinus = initMinus
        };

        DialogResult = true;
    }

    /// <summary>解析预设分值：允许留空、前后空格，负数按绝对值处理（扣分栏只填数字）</summary>
    private static int ParseNonNegative(string text)
    {
        var value = text.Trim().TrimStart('+', '-', '＋', '－').Trim();
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return 0;
        return Math.Abs(n);
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    /// <summary>弹出编辑框，返回是否保存成功</summary>
    public static bool ShowEditor(Window? owner, Student? student)
    {
        var window = new StudentEditorWindow(student);
        if (owner is { IsVisible: true }) window.Owner = owner;

        if (window.ShowDialog() != true || window.Result is null) return false;

        if (window.Result.Id == 0) StudentRepository.Add(window.Result);
        else StudentRepository.Update(window.Result);

        return true;
    }
}

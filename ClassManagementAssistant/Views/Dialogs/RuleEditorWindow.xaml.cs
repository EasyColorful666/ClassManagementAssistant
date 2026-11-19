using System.Globalization;
using System.Windows;
using System.Windows.Input;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class RuleEditorWindow : Window
{
    private readonly long _id;

    public RuleEditorWindow(ScoreRule? rule, string defaultCategory)
    {
        InitializeComponent();

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        if (rule is null)
        {
            TitleText.Text = "添加规则";
            _id = 0;
            ImproveRadio.IsChecked = defaultCategory == ScoreCategory.Improve;
            PraiseRadio.IsChecked = defaultCategory != ScoreCategory.Improve;
        }
        else
        {
            TitleText.Text = "编辑规则";
            _id = rule.Id;
            NameBox.Text = rule.Name;
            IconBox.Text = rule.Icon;
            DeltaBox.Text = Math.Abs(rule.Delta).ToString();
            PraiseRadio.IsChecked = rule.IsPraise;
            ImproveRadio.IsChecked = !rule.IsPraise;
        }

        Loaded += (_, _) => NameBox.Focus();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageWindow.Show(this, "请填写规则名称。", "还差一点");
            return;
        }

        if (!int.TryParse(DeltaBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ||
            value == 0)
        {
            MessageWindow.Show(this, "分值需要是不为 0 的整数。", "数值不正确");
            return;
        }

        var isPraise = PraiseRadio.IsChecked == true;
        var model = new ScoreRule
        {
            Id = _id,
            Name = name,
            Icon = string.IsNullOrWhiteSpace(IconBox.Text) ? "⭐" : IconBox.Text.Trim(),
            Delta = isPraise ? Math.Abs(value) : -Math.Abs(value),
            Category = isPraise ? ScoreCategory.Praise : ScoreCategory.Improve,
            IsEnabled = true
        };

        if (_id == 0) ScoreRepository.AddRule(model);
        else ScoreRepository.UpdateRule(model);

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    public static bool ShowEditor(Window? owner, ScoreRule? rule, string defaultCategory)
    {
        var window = new RuleEditorWindow(rule, defaultCategory);
        if (owner is { IsVisible: true }) window.Owner = owner;
        return window.ShowDialog() == true;
    }
}

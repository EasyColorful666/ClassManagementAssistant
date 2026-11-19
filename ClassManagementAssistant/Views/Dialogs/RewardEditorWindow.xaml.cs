using System.Globalization;
using System.Windows;
using System.Windows.Input;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;

namespace ClassManagementAssistant.Views.Dialogs;

public partial class RewardEditorWindow : Window
{
    private readonly long _id;

    public RewardEditorWindow(Reward? reward)
    {
        InitializeComponent();

        HeaderArea.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        };

        if (reward is null)
        {
            TitleText.Text = "添加奖品";
            _id = 0;
            UnlimitedBox.IsChecked = true;   // 默认不限量
            StockBox.Text = "20";
            StockBox.IsEnabled = false;
        }
        else
        {
            TitleText.Text = "编辑奖品";
            _id = reward.Id;
            IconBox.Text = reward.Icon;
            NameBox.Text = reward.Name;
            CostBox.Text = reward.Cost.ToString();
            var unlimited = reward.Stock < 0;
            UnlimitedBox.IsChecked = unlimited;
            StockBox.Text = unlimited ? "20" : reward.Stock.ToString();
            StockBox.IsEnabled = !unlimited;
            DescBox.Text = reward.Description;
            ActiveBox.IsChecked = reward.IsActive;
        }

        Loaded += (_, _) => NameBox.Focus();
    }

    private void OnUnlimitedChanged(object sender, RoutedEventArgs e)
    {
        if (StockBox is null) return;
        StockBox.IsEnabled = UnlimitedBox.IsChecked != true;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageWindow.Show(this, "请填写奖品名称。", "还差一点");
            return;
        }

        if (!int.TryParse(CostBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var cost) ||
            cost <= 0)
        {
            MessageWindow.Show(this, "所需积分需要是大于 0 的整数。", "数值不正确");
            return;
        }

        var stock = -1;   // -1 = 不限量
        if (UnlimitedBox.IsChecked != true)
        {
            if (!int.TryParse(StockBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out stock) ||
                stock < 0)
            {
                MessageWindow.Show(this, "库存请填写 0 或正整数；要无限量请勾选「不限量」。", "数值不正确");
                return;
            }
        }

        var model = new Reward
        {
            Id = _id,
            Name = name,
            Icon = string.IsNullOrWhiteSpace(IconBox.Text) ? "🎁" : IconBox.Text.Trim(),
            Cost = cost,
            Stock = stock,
            Description = DescBox.Text.Trim(),
            IsActive = ActiveBox.IsChecked == true
        };

        if (_id == 0) RewardRepository.Add(model);
        else RewardRepository.Update(model);

        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    public static bool ShowEditor(Window? owner, Reward? reward)
    {
        var window = new RewardEditorWindow(reward);
        if (owner is { IsVisible: true }) window.Owner = owner;
        return window.ShowDialog() == true;
    }
}

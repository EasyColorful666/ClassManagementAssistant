using System.Collections.ObjectModel;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Models;
using ClassManagementAssistant.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassManagementAssistant.ViewModels;

public class RewardCardViewModel
{
    public RewardCardViewModel(Reward model) => Model = model;

    public Reward Model { get; }
    public long Id => Model.Id;
    public string Name => Model.Name;
    public string Icon => string.IsNullOrWhiteSpace(Model.Icon) ? "🎁" : Model.Icon;
    public string Description => string.IsNullOrWhiteSpace(Model.Description) ? "暂无说明" : Model.Description;
    public int Cost => Model.Cost;
    public int Stock => Model.Stock;
    public bool IsActive => Model.IsActive;

    public bool IsSoldOut => Model.Stock == 0;
    public string StockText => Model.Stock < 0 ? "不限量" : Model.Stock == 0 ? "已兑完" : $"剩余 {Model.Stock}";

    public string CostText => $"{Model.Cost} 分";
}

/// <summary>奖品兑换页</summary>
public partial class RewardsViewModel : ObservableObject
{
    public ObservableCollection<RewardCardViewModel> Rewards { get; } = new();
    public ObservableCollection<RedeemRecord> History { get; } = new();

    [ObservableProperty]
    private int _rewardCount;

    [ObservableProperty]
    private int _redeemCount;

    [ObservableProperty]
    private int _soldOutCount;

    public void Refresh()
    {
        Rewards.Clear();
        foreach (var r in RewardRepository.GetAll(includeInactive: true))
            Rewards.Add(new RewardCardViewModel(r));

        History.Clear();
        foreach (var h in RewardRepository.GetRecords(limit: 100))
            History.Add(h);

        RewardCount = Rewards.Count(x => x.IsActive);
        SoldOutCount = Rewards.Count(x => x.IsSoldOut);
        RedeemCount = RewardRepository.RedeemCount();
    }

    [RelayCommand]
    private void AddReward()
    {
        if (Dialogs.EditReward(null)) Refresh();
    }

    [RelayCommand]
    private void EditReward(RewardCardViewModel? card)
    {
        if (card is null) return;
        if (Dialogs.EditReward(card.Model)) Refresh();
    }

    [RelayCommand]
    private void DeleteReward(RewardCardViewModel? card)
    {
        if (card is null) return;
        if (!Dialogs.Confirm($"确定删除奖品「{card.Name}」吗？", "删除奖品")) return;
        RewardRepository.Delete(card.Id);
        Refresh();
    }

    [RelayCommand]
    private void Redeem(RewardCardViewModel? card)
    {
        if (card is null) return;

        if (card.IsSoldOut)
        {
            Dialogs.Info($"「{card.Name}」已经兑完了，请先补货。", "兑换奖品");
            return;
        }

        var students = StudentRepository.GetAll()
            .Where(s => s.TotalScore >= card.Cost)
            .Select(s => new StudentCardViewModel(s))
            .ToList();

        if (students.Count == 0)
        {
            Dialogs.Info($"目前没有学生积分足够兑换「{card.Name}」（需要 {card.Cost} 分）。", "兑换奖品");
            return;
        }

        var picked = Dialogs.PickStudent(students, card.Name, card.Cost);
        if (picked is null) return;

        var (ok, message) = RewardRepository.Redeem(picked.Id, card.Model);
        if (ok)
        {
            Dialogs.Toast(message, "兑换成功");
            Refresh();
        }
        else
        {
            Dialogs.Info(message, "兑换失败");
        }
    }

    [RelayCommand]
    private void RefreshData() => Refresh();
}

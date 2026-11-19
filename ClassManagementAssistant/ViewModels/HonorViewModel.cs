using System.Collections.ObjectModel;
using System.Windows.Media;
using ClassManagementAssistant.Data;
using ClassManagementAssistant.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassManagementAssistant.ViewModels;

public class RankItem
{
    public int Rank { get; init; }
    public long StudentId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string GroupText { get; init; } = string.Empty;
    public string Initial { get; init; } = "?";
    public Brush AvatarBrush { get; init; } = Brushes.Gray;
    public int Score { get; init; }
    public int TotalScore { get; init; }
    public int PraiseCount { get; init; }
    public int ImproveCount { get; init; }

    public bool IsTop3 => Rank <= 3;
    public string RankText => Rank.ToString();
    public string ScoreText => Score > 0 ? $"+{Score}" : Score.ToString();
}

/// <summary>光荣榜</summary>
public partial class HonorViewModel : ObservableObject
{
    public ObservableCollection<RankItem> Podium { get; } = new();
    public ObservableCollection<RankItem> Ranking { get; } = new();
    public ObservableCollection<string> Periods { get; } = new() { "总榜", "本月", "本周", "今日" };

    [ObservableProperty]
    private string _selectedPeriod = "总榜";

    [ObservableProperty]
    private int _participantCount;

    [ObservableProperty]
    private int _averageScore;

    [ObservableProperty]
    private int _topScore;

    [ObservableProperty]
    private string _periodCaption = "累计积分排行";

    partial void OnSelectedPeriodChanged(string value) => Refresh();

    public void Refresh()
    {
        var (from, to, caption) = GetRange(SelectedPeriod);
        PeriodCaption = caption;

        var students = StudentRepository.GetAll();
        var stats = ScoreRepository.GetStats();
        var periodScores = from.HasValue
            ? ScoreRepository.GetPeriodScores(from.Value, to!.Value)
            : new Dictionary<long, int>();

        var items = students.Select(s =>
        {
            var score = from.HasValue ? periodScores.GetValueOrDefault(s.Id) : s.TotalScore;
            stats.TryGetValue(s.Id, out var st);
            return new RankItem
            {
                StudentId = s.Id,
                Name = s.Name,
                GroupText = string.IsNullOrWhiteSpace(s.GroupName) ? "未分组" : s.GroupName,
                Initial = AvatarPalette.InitialOf(s.Name),
                AvatarBrush = AvatarPalette.Get(s.AvatarSeed),
                Score = score,
                TotalScore = s.TotalScore,
                PraiseCount = st.Praise,
                ImproveCount = st.Improve
            };
        })
        .OrderByDescending(x => x.Score)
        .ThenByDescending(x => x.TotalScore)
        .ThenBy(x => x.Name)
        .ToList();

        Podium.Clear();
        Ranking.Clear();

        var ranked = new List<RankItem>();
        var rank = 1;
        foreach (var item in items)
        {
            ranked.Add(new RankItem
            {
                Rank = rank,
                StudentId = item.StudentId,
                Name = item.Name,
                GroupText = item.GroupText,
                Initial = item.Initial,
                AvatarBrush = item.AvatarBrush,
                Score = item.Score,
                TotalScore = item.TotalScore,
                PraiseCount = item.PraiseCount,
                ImproveCount = item.ImproveCount
            });
            rank++;
        }

        // 领奖台按 2 / 1 / 3 顺序排列，中间最高
        var top = ranked.Take(3).ToList();
        if (top.Count == 1)
        {
            Podium.Add(top[0]);
        }
        else if (top.Count >= 2)
        {
            Podium.Add(top[1]);
            Podium.Add(top[0]);
            if (top.Count >= 3) Podium.Add(top[2]);
        }

        foreach (var r in ranked.Skip(3)) Ranking.Add(r);

        ParticipantCount = items.Count;
        AverageScore = items.Count == 0 ? 0 : (int)Math.Round(items.Average(x => x.Score));
        TopScore = items.Count == 0 ? 0 : items.Max(x => x.Score);
    }

    private static (DateTime? From, DateTime? To, string Caption) GetRange(string period)
    {
        var today = DateTime.Today;
        var endOfToday = today.AddDays(1).AddSeconds(-1);
        return period switch
        {
            "今日" => (today, endOfToday, "今日积分排行"),
            "本周" => (StartOfWeek(today), endOfToday, "本周积分排行"),
            "本月" => (new DateTime(today.Year, today.Month, 1), endOfToday, "本月积分排行"),
            _ => (null, null, "累计积分排行")
        };
    }

    private static DateTime StartOfWeek(DateTime date)
    {
        var diff = ((int)date.DayOfWeek + 6) % 7; // 周一为一周起点
        return date.AddDays(-diff);
    }

    [RelayCommand]
    private void RefreshData() => Refresh();
}

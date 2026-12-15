using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using ClassManagementAssistant.Services.Dictation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClassManagementAssistant.ViewModels;

public enum DictationStage
{
    Setup,
    Running,
    Review
}

/// <summary>教材列表里的一项</summary>
public sealed class TextbookChoice
{
    public TextbookChoice(Textbook book) => Book = book;

    public Textbook Book { get; }
    public string Name => Book.Name;
    public string Edition => Book.Edition;
    public string Caption => $"{Book.Units.Count} 单元 · {Book.WordCount} 词";
}

/// <summary>单元勾选项</summary>
public partial class UnitChoice : ObservableObject
{
    public UnitChoice(Unit unit) => Unit = unit;

    public Unit Unit { get; }
    public string Name => Unit.Name;
    public int Count => Unit.Words.Count;

    [ObservableProperty]
    private bool _isChecked = true;
}

/// <summary>单词勾选项（默认不勾选，全部显示，由老师自己挑词）</summary>
public partial class WordChoice : ObservableObject
{
    public WordChoice(WordEntry entry) => Entry = entry;

    public WordEntry Entry { get; }
    public string Word => Entry.Word;
    public string Chinese => Entry.Chinese;
    public string UnitName => Entry.UnitName;
    public bool HasChinese => !string.IsNullOrWhiteSpace(Entry.Chinese);

    [ObservableProperty]
    private bool _isChecked;
}

/// <summary>回顾页的一行</summary>
public sealed class ReviewWord
{
    public int Number { get; init; }
    public string Word { get; init; } = "";
    public string Chinese { get; init; } = "";
    public string UnitName { get; init; } = "";
    public bool Listened { get; init; }
}

/// <summary>
/// 英语单词听写。业务逻辑沿用独立的 CuiDictation 项目（Core / Speech 原样移植），
/// 这里只把「控制台主流程」改写成界面状态机：选词 → 听写 → 回顾。
/// </summary>
public partial class DictationViewModel : ObservableObject
{
    /// <summary>遍与遍之间的固定停顿（跟原版一致，不随设置变化）</summary>
    private const int RepeatGapMs = 550;

    private readonly DictationPaths _paths;
    private readonly List<Textbook> _books = new();
    private readonly List<WordEntry> _runWords = new();
    private readonly HashSet<int> _listened = new();

    private ITtsEngine? _engine;
    private SpeechService? _speech;
    private CancellationTokenSource? _speakCts;
    private DispatcherTimer? _countdown;
    private DispatcherTimer? _clockTimer;
    private readonly Stopwatch _clock = new();
    private string? _lastSpeechError;
    private bool _autoAdvancing;

    /// <summary>
    /// 不真正出声，只走完整个流程。
    /// 用途：没有音箱时先过一遍词、以及自动化自检（测试机上不能真放声音）。
    /// </summary>
    public bool Mute { get; set; }

    public DictationViewModel()
    {
        _paths = DictationPaths.Discover();
        try
        {
            _books = TextbookRepository.LoadAll(_paths.TextbookDir);
            Pronunciation.Load(_paths.PronunciationFile);
        }
        catch
        {
            // 教材坏了也不能影响主程序启动，界面上会显示"没有找到教材"
        }
    }

    // ---------------- 数据 ----------------

    public ObservableCollection<TextbookChoice> Books { get; } = new();
    public ObservableCollection<UnitChoice> Units { get; } = new();
    public ObservableCollection<WordChoice> Words { get; } = new();
    public ObservableCollection<WordChoice> VisibleWords { get; } = new();
    public ObservableCollection<ReviewWord> ReviewWords { get; } = new();

    // ---------------- 界面状态 ----------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSetup))]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    [NotifyPropertyChangedFor(nameof(IsReview))]
    private DictationStage _stage = DictationStage.Setup;

    public bool IsSetup => Stage == DictationStage.Setup;
    public bool IsRunning => Stage == DictationStage.Running;
    public bool IsReview => Stage == DictationStage.Review;

    [ObservableProperty]
    private string _engineText = "";

    [ObservableProperty]
    private string _engineHint = "";

    [ObservableProperty]
    private string _statusText = "";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyText = "";

    [ObservableProperty]
    private double _busyProgress;

    // ---------------- 选词 ----------------

    [ObservableProperty]
    private TextbookChoice? _selectedBook;

    [ObservableProperty]
    private string _wordFilter = "";

    [ObservableProperty]
    private int _selectedWordCount;

    [ObservableProperty]
    private int _totalWordCount;

    // ---------------- 听写参数 ----------------

    [ObservableProperty]
    private int _repeat = 2;

    [ObservableProperty]
    private double _pauseSeconds = 8;

    /// <summary>1 慢 / 2 正常 / 3 快（默认正常：Piper 在 1.0 倍速下咬字最清楚自然）</summary>
    [ObservableProperty]
    private int _speed = 2;

    // ---------------- 听写过程 ----------------

    [ObservableProperty]
    private int _currentIndex;

    [ObservableProperty]
    private string _positionText = "";

    [ObservableProperty]
    private bool _isSpeaking;

    [ObservableProperty]
    private double _countdownLeft;

    /// <summary>正在倒计时（自动模式且还有剩余时间）——圆环里显示秒数</summary>
    public bool IsCounting => PauseSeconds > 0 && CountdownLeft > 0;

    partial void OnCountdownLeftChanged(double value) => OnPropertyChanged(nameof(IsCounting));

    [ObservableProperty]
    private double _countdownProgress;

    [ObservableProperty]
    private string _elapsedText = "00:00";

    [ObservableProperty]
    private Geometry? _ringGeometry;

    [ObservableProperty]
    private string _summaryText = "";

    // ---------------- 生命周期 ----------------

    /// <summary>每次切到听写页时调用</summary>
    public void Refresh()
    {
        if (Books.Count == 0) LoadBooks();

        var model = _paths.HasPiper ? _paths.PiperModel : null;
        if (model is not null)
        {
            EngineText = $"Piper 神经语音 · {Path.GetFileNameWithoutExtension(model)}";
            EngineHint = "离线合成，发音自然；首次使用会先生成语音缓存";
        }
        else
        {
            EngineText = "Windows 本地语音";
            EngineHint = "没找到 Piper 语音包，先用系统语音兜底；音质一般，且需要系统装有英语语音";
        }

        if (Books.Count == 0)
            StatusText = $"没有找到教材数据：{_paths.TextbookDir}";
    }

    /// <summary>离开听写页时调用：别让音频在后台继续响</summary>
    public void Suspend()
    {
        CancelSpeech();
        StopTimers();
    }

    private void LoadBooks()
    {
        foreach (var b in _books) Books.Add(new TextbookChoice(b));
        if (Books.Count > 0) SelectedBook = Books[0];
    }

    partial void OnSelectedBookChanged(TextbookChoice? value)
    {
        Units.Clear();
        if (value is null)
        {
            RebuildWords();
            return;
        }

        foreach (var u in value.Book.Units) Units.Add(new UnitChoice(u));
        RebuildWords();
    }

    partial void OnWordFilterChanged(string value) => ApplyFilter();

    partial void OnRepeatChanged(int value)
    {
        if (value < 1) Repeat = 1;
        else if (value > 5) Repeat = 5;
    }

    /// <summary>单元勾选变了 → 重建候选词表</summary>
    [RelayCommand]
    private void ToggleUnit(UnitChoice? unit)
    {
        if (unit is null) return;
        unit.IsChecked = !unit.IsChecked;
        RebuildWords();
    }

    private void RebuildWords()
    {
        Words.Clear();
        if (SelectedBook is not null)
        {
            foreach (var unit in Units.Where(u => u.IsChecked))
            {
                foreach (var w in unit.Unit.Words)
                {
                    var choice = new WordChoice(w);
                    choice.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(WordChoice.IsChecked)) UpdateSelectedCount();
                    };
                    Words.Add(choice);
                }
            }
        }

        ApplyFilter();
        UpdateSelectedCount();
    }

    private void ApplyFilter()
    {
        VisibleWords.Clear();
        var key = WordFilter?.Trim() ?? "";
        foreach (var w in Words)
        {
            if (key.Length == 0
                || w.Word.Contains(key, StringComparison.OrdinalIgnoreCase)
                || w.Chinese.Contains(key, StringComparison.Ordinal))
            {
                VisibleWords.Add(w);
            }
        }
    }

    private void UpdateSelectedCount()
    {
        SelectedWordCount = Words.Count(w => w.IsChecked);
        TotalWordCount = Words.Count;
    }

    [RelayCommand]
    private void ToggleWord(WordChoice? word)
    {
        if (word is null) return;
        word.IsChecked = !word.IsChecked;
    }

    [RelayCommand]
    private void SelectAllUnits()
    {
        foreach (var u in Units) u.IsChecked = true;
        RebuildWords();
    }

    [RelayCommand]
    private void ClearUnits()
    {
        foreach (var u in Units) u.IsChecked = false;
        RebuildWords();
    }

    [RelayCommand]
    private void SelectAllWords()
    {
        foreach (var w in Words) w.IsChecked = true;
    }

    [RelayCommand]
    private void ClearWords()
    {
        foreach (var w in Words) w.IsChecked = false;
    }

    // ---------------- 开始听写 ----------------

    private double SpeedScale => Speed switch { 1 => 1.12, 3 => 0.9, _ => 1.0 };

    [RelayCommand]
    private async Task StartDictationAsync()
    {
        var chosen = Words.Where(w => w.IsChecked).Select(w => w.Entry).ToList();
        if (chosen.Count == 0)
        {
            StatusText = "先勾几个单词再开始吧";
            return;
        }

        _runWords.Clear();
        _runWords.AddRange(chosen);
        StatusText = "";

        if (!await PrepareSpeechAsync()) return;

        _listened.Clear();
        _runIndex = 0;
        Stage = DictationStage.Running;
        _clock.Restart();
        StartClockTimer();
        await PlayCurrentAsync();
    }

    /// <summary>准备语音：优先 Piper，失败自动退回 SAPI 再试一次</summary>
    private async Task<bool> PrepareSpeechAsync()
    {
        IsBusy = true;
        BusyProgress = 0;
        BusyText = "正在准备语音…";

        try
        {
            EnsureEngine();
            _speech = new SpeechService(_engine!, _paths.CacheDir, SpeedScale);
            await PrewarmAsync(_speech);
            BusyProgress = 1;
            BusyText = $"语音已就绪 · {_engine!.DisplayName}";
            await Task.Delay(320);   // 让人看清这一行，不然一闪就进听写页
            IsBusy = false;
            return true;
        }
        catch (Exception first)
        {
            // Piper 跑不起来（缺少 espeak 数据 / 32 位系统 / 模型损坏）→ 退回系统语音
            if (_engine is PiperEngine)
            {
                try
                {
                    _engine.Dispose();
                    _engine = new SapiEngine();
                    EngineText = _engine.DisplayName;
                    EngineHint = "Piper 不可用，已回退到 Windows 本地语音";
                    _speech = new SpeechService(_engine, _paths.CacheDir, SpeedScale);
                    await PrewarmAsync(_speech);
                    IsBusy = false;
                    return true;
                }
                catch (Exception second)
                {
                    IsBusy = false;
                    StatusText = $"语音不可用：{second.Message}";
                    return false;
                }
            }

            IsBusy = false;
            StatusText = $"语音不可用：{first.Message}";
            return false;
        }
    }

    private async Task PrewarmAsync(SpeechService speech)
    {
        var words = _runWords.ToList();
        await Task.Run(() =>
        {
            speech.Prewarm(words, (done, all) =>
            {
                var progress = all == 0 ? 0 : (double)done / all;
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    BusyProgress = progress;
                    BusyText = $"正在生成语音 {done}/{all}";
                });
            });
        });
    }

    private void EnsureEngine()
    {
        if (_engine is not null) return;

        if (_paths.HasPiper && _paths.PiperModel is { } model)
        {
            var cfg = model + ".json";
            _engine = new PiperEngine(_paths.PiperExe, model, File.Exists(cfg) ? cfg : null);
        }
        else
        {
            _engine = new SapiEngine();
        }

        EngineText = _engine.DisplayName;
    }

    // ---------------- 听写循环 ----------------

    private int _runIndex;

    private WordEntry? Current => _runIndex >= 0 && _runIndex < _runWords.Count ? _runWords[_runIndex] : null;

    /// <summary>只给自检用：当前正在读的词（界面上不允许显示它）</summary>
    internal string DebugCurrentWord => Current?.Word ?? "";

    private async Task PlayCurrentAsync()
    {
        var word = Current;
        if (word is null) return;

        var indexAtStart = _runIndex;
        PositionText = $"还剩 {_runWords.Count - _runIndex} 个单词";
        StopCountdown();
        CountdownLeft = 0;
        CountdownProgress = 0;
        RingGeometry = null;

        await SpeakAsync(word);

        // 朗读期间用户点了下一个/上一个/退出，就不要再起倒计时
        if (Stage != DictationStage.Running || _runIndex != indexAtStart) return;

        if (!string.IsNullOrWhiteSpace(_lastSpeechError))
        {
            StatusText = $"朗读失败：{_lastSpeechError}";
            _lastSpeechError = null;
        }

        StartCountdown();
    }

    private async Task SpeakAsync(WordEntry word)
    {
        var speech = _speech;
        if (speech is null) return;

        CancelSpeech();

        if (Mute)
        {
            // 静音：不播放也不合成，只保留一点节奏感
            await Task.Delay(120);
            return;
        }

        var cts = new CancellationTokenSource();
        _speakCts = cts;

        IsSpeaking = true;
        int repeat = Math.Clamp(Repeat, 1, 5);

        try
        {
            await Task.Run(() =>
            {
                for (int i = 0; i < repeat; i++)
                {
                    if (cts.IsCancellationRequested) return;
                    try
                    {
                        speech.Speak(word.Word, word.SpeakAs);
                    }
                    catch (Exception ex)
                    {
                        _lastSpeechError = ex.Message;
                        return;
                    }

                    if (i < repeat - 1) Thread.Sleep(RepeatGapMs);
                }
            });
        }
        finally
        {
            if (ReferenceEquals(_speakCts, cts)) IsSpeaking = false;
        }
    }

    private void CancelSpeech()
    {
        try { _speakCts?.Cancel(); } catch { }
        try { AudioPlayer.Stop(); } catch { }
    }

    // ---------------- 倒计时 ----------------

    private void StartCountdown()
    {
        StopCountdown();

        if (PauseSeconds <= 0)
        {
            CountdownLeft = 0;
            CountdownProgress = 0;
            RingGeometry = null;
            return;
        }

        CountdownLeft = PauseSeconds;
        CountdownProgress = 1;
        UpdateRing();

        var timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(80)
        };
        timer.Tick += (_, _) =>
        {
            CountdownLeft = Math.Max(0, CountdownLeft - timer.Interval.TotalSeconds);
            CountdownProgress = PauseSeconds <= 0 ? 0 : CountdownLeft / PauseSeconds;
            UpdateRing();

            if (CountdownLeft > 0) return;

            StopCountdown();
            _ = AdvanceAsync();
        };
        _countdown = timer;
        timer.Start();
    }

    private void StopCountdown()
    {
        _countdown?.Stop();
        _countdown = null;
    }

    private void UpdateRing() => RingGeometry = BuildRing(CountdownProgress);

    /// <summary>
    /// 生成圆环进度弧。坐标必须和 XAML 里的底圈完全对齐：
    /// 外框 300×300，底圈 Ellipse 宽 262 → 圆心 (150,150)、半径 131。
    /// （之前按 130 算，弧会比底圈偏左上 20 像素，看着就是"歪的"。）
    /// </summary>
    public static Geometry BuildRing(double progress)
    {
        const double radius = 131;
        const double center = 150;
        double p = Math.Clamp(progress, 0, 1);

        var geo = new StreamGeometry();
        if (p <= 0.0005)
        {
            geo.Freeze();
            return geo;
        }

        using (var ctx = geo.Open())
        {
            var start = new Point(center, center - radius);
            ctx.BeginFigure(start, false, false);

            if (p >= 0.9995)
            {
                // 整圈：拆成两个半圆，ArcTo 一次画不了 360°
                ctx.ArcTo(new Point(center, center + radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
                ctx.ArcTo(new Point(center, center - radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, true, false);
            }
            else
            {
                // 从 12 点开始顺时针消耗
                double angle = -Math.PI / 2 + p * 2 * Math.PI;
                var end = new Point(center + radius * Math.Cos(angle), center + radius * Math.Sin(angle));
                ctx.ArcTo(end, new Size(radius, radius), 0, p > 0.5, SweepDirection.Clockwise, true, false);
            }
        }

        geo.Freeze();
        return geo;
    }

    private void StartClockTimer()
    {
        StopClockTimer();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            var t = _clock.Elapsed;
            ElapsedText = $"{(int)t.TotalMinutes:00}:{t.Seconds:00}";
        };
        _clockTimer = timer;
        timer.Start();
    }

    private void StopClockTimer()
    {
        _clockTimer?.Stop();
        _clockTimer = null;
    }

    private void StopTimers()
    {
        StopCountdown();
        StopClockTimer();
        if (Stage == DictationStage.Running) _clock.Stop();
    }

    // ---------------- 操作 ----------------

    private async Task AdvanceAsync()
    {
        if (Stage != DictationStage.Running || _autoAdvancing) return;
        _autoAdvancing = true;
        try
        {
            await MoveAsync(1);
        }
        finally
        {
            _autoAdvancing = false;
        }
    }

    private async Task MoveAsync(int delta)
    {
        if (Stage != DictationStage.Running) return;

        CancelSpeech();
        StopCountdown();
        _listened.Add(_runIndex);

        var next = _runIndex + delta;
        if (next >= _runWords.Count)
        {
            Finish();
            return;
        }

        if (next < 0) next = 0;
        _runIndex = next;
        await PlayCurrentAsync();
    }

    [RelayCommand]
    private Task Next() => MoveAsync(1);

    [RelayCommand]
    private Task Previous() => MoveAsync(-1);

    [RelayCommand]
    private async Task RepeatWord()
    {
        if (Stage != DictationStage.Running) return;
        await PlayCurrentAsync();
    }

    [RelayCommand]
    private void Finish()
    {
        CancelSpeech();
        StopTimers();
        _clock.Stop();
        _listened.Add(_runIndex);

        Stage = DictationStage.Review;
        ReviewWords.Clear();

        var total = _runWords.Count;
        var minutes = (int)_clock.Elapsed.TotalMinutes;
        var seconds = _clock.Elapsed.Seconds;
        SummaryText = $"本次听写 {Math.Min(_listened.Count, total)} / {total} 个单词 · 用时 {minutes} 分 {seconds} 秒";

        for (int i = 0; i < total; i++)
        {
            var w = _runWords[i];
            ReviewWords.Add(new ReviewWord
            {
                Number = i + 1,
                Word = w.Word,
                Chinese = w.Chinese,
                UnitName = w.UnitName,
                Listened = _listened.Contains(i)
            });
        }
    }

    /// <summary>回顾页：换一批词，回到选词</summary>
    [RelayCommand]
    private void BackToSetup()
    {
        Stage = DictationStage.Setup;
        ReviewWords.Clear();
    }

    /// <summary>回顾页：同一批词再来一遍</summary>
    [RelayCommand]
    private async Task RestartAsync()
    {
        _listened.Clear();
        _runIndex = 0;
        Stage = DictationStage.Running;
        _clock.Restart();
        StartClockTimer();
        await PlayCurrentAsync();
    }
}

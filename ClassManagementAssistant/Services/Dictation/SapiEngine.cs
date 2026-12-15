using System.IO;
using System.Speech.Synthesis;

namespace ClassManagementAssistant.Services.Dictation;

/// <summary>
/// Windows 自带的 SAPI5 语音（离线兜底）。
/// 没有下载 Piper 模型时自动启用，音质不如神经语音，但胜在开箱即用。
/// </summary>
public sealed class SapiEngine : ITtsEngine
{
    private readonly SpeechSynthesizer _synth;
    public string Id { get; } = "sapi";
    public string DisplayName { get; }

    public SapiEngine()
    {
        _synth = new SpeechSynthesizer();
        var voice = PickVoice(_synth);
        if (voice is not null)
        {
            try { _synth.SelectVoice(voice.Name); } catch { }
        }
        DisplayName = $"Windows 本地语音（{voice?.Name ?? "默认"}）";
    }

    private static VoiceInfo? PickVoice(SpeechSynthesizer synth)
    {
        var voices = synth.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo).ToList();
        if (voices.Count == 0) return null;

        var english = voices.Where(v => v.Culture.TwoLetterISOLanguageName
            .Equals("en", StringComparison.OrdinalIgnoreCase)).ToList();
        var pool = english.Count > 0 ? english : voices;

        string[] prefer = { "Natural", "Aria", "Jenny", "Guy", "Sonia", "Ryan", "Zira", "David", "Mark", "Hazel" };
        foreach (var key in prefer)
        {
            var hit = pool.FirstOrDefault(v => v.Name.Contains(key, StringComparison.OrdinalIgnoreCase));
            if (hit is not null) return hit;
        }
        return pool[0];
    }

    public IReadOnlyList<string> SynthesizeBatch(IReadOnlyList<string> texts, double lengthScale, string outDir)
    {
        var result = new List<string>(texts.Count);
        // lengthScale 越小越快；SAPI 的 Rate 范围 -10..10
        var rate = (int)Math.Round((1.0 - lengthScale) * 12.0);
        rate = Math.Clamp(rate, -10, 10);
        _synth.Rate = rate;

        for (int i = 0; i < texts.Count; i++)
        {
            var path = Path.Combine(outDir, $"{i + 1}.wav");
            _synth.SetOutputToWaveFile(path);
            _synth.Speak(texts[i]);
            _synth.SetOutputToNull();
            result.Add(path);
        }
        return result;
    }

    public void Play(string wavPath) => AudioPlayer.Play(wavPath);

    public void Dispose() => _synth.Dispose();
}

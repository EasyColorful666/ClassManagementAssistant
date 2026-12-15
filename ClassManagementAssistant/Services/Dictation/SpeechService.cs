using System.IO;
using System.Security.Cryptography;
using System.Text;
using ClassManagementAssistant.Services.Dictation;

namespace ClassManagementAssistant.Services.Dictation;

/// <summary>语音服务：负责"文本 → 可播放 wav"，并做磁盘缓存，第二次听同一个词几乎零延迟。</summary>
public sealed class SpeechService : IDisposable
{
    private readonly ITtsEngine _engine;
    private readonly string _cacheDir;
    private readonly double _lengthScale;

    public string EngineName => _engine.DisplayName;
    public double LengthScale => _lengthScale;

    public SpeechService(ITtsEngine engine, string cacheRoot, double lengthScale)
    {
        _engine = engine;
        _lengthScale = lengthScale;
        _cacheDir = Path.Combine(cacheRoot, engine.Id.Replace(':', '_'));
        Directory.CreateDirectory(_cacheDir);
    }

    /// <summary>
    /// 缓存键里带 v2：音频后处理（头尾补静音 / 归一化）上线后，旧缓存的 wav 不能再用，
    /// 换个前缀让它们自然失效，不用手工删缓存目录。
    /// </summary>
    private const string CacheFormatVersion = "wav2";

    private string CachePath(string speakText)
    {
        var raw = $"{CacheFormatVersion}|{_lengthScale:0.00}|{speakText}";
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)))[..20].ToLowerInvariant();
        return Path.Combine(_cacheDir, hash + ".wav");
    }

    /// <summary>对合成出来的 wav 做统一后处理；失败不影响原音频可用</summary>
    private static void Enhance(string wavPath)
    {
        try { WavPostProcessor.ProcessFile(wavPath); }
        catch { /* 后处理只是锦上添花，别让它挡住听写 */ }
    }

    /// <summary>预生成整批词的语音，避免听写过程中卡顿。</summary>
    public void Prewarm(IReadOnlyList<WordEntry> words, Action<int, int>? progress = null)
    {
        var pending = new List<(string speak, string path)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var w in words)
        {
            var speak = Pronunciation.ToSpeakable(w.Word, w.SpeakAs);
            if (string.IsNullOrWhiteSpace(speak)) continue;
            if (!seen.Add(speak)) continue;
            var path = CachePath(speak);
            if (!File.Exists(path)) pending.Add((speak, path));
        }

        if (pending.Count == 0) return;

        var tmp = Path.Combine(Path.GetTempPath(), "cuidictation_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var files = _engine.SynthesizeBatch(pending.Select(p => p.speak).ToList(), _lengthScale, tmp);
            for (int i = 0; i < pending.Count && i < files.Count; i++)
            {
                if (!File.Exists(files[i])) continue;
                Enhance(files[i]);
                File.Copy(files[i], pending[i].path, overwrite: true);
                progress?.Invoke(i + 1, pending.Count);
            }
        }
        finally
        {
            try { Directory.Delete(tmp, recursive: true); } catch { }
        }
    }

    /// <summary>播放一个词（内部自动做缩写读音改写 + 缓存）。</summary>
    public void Speak(string word, string? speakAs = null)
    {
        var speak = Pronunciation.ToSpeakable(word, speakAs);
        if (string.IsNullOrWhiteSpace(speak)) return;

        var path = CachePath(speak);
        if (!File.Exists(path))
        {
            var tmp = Path.Combine(Path.GetTempPath(), "cuidictation_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                var files = _engine.SynthesizeBatch(new[] { speak }, _lengthScale, tmp);
                if (files.Count > 0 && File.Exists(files[0]))
                {
                    Enhance(files[0]);
                    File.Copy(files[0], path, overwrite: true);
                }
            }
            finally
            {
                try { Directory.Delete(tmp, recursive: true); } catch { }
            }
        }

        if (File.Exists(path)) _engine.Play(path);
    }

    /// <summary>引擎由调用方统一持有与释放，这里只清理自身状态。</summary>
    public void Dispose() { }
}

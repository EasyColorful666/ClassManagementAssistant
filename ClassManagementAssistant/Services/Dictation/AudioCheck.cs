using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ClassManagementAssistant.Services.Dictation;

/// <summary>
/// 诊断用：真实走一遍合成 + 音频后处理（不播放、不出声），检查每个词的头尾留白、峰值和淡入淡出。
/// 对应启动参数 <c>--audiocheck</c>，结果写到 C:\temp\shots\audiocheck.txt。
/// </summary>
public static class AudioCheck
{
    public static string Run()
    {
        var sb = new StringBuilder();
        var paths = DictationPaths.Discover();
        sb.AppendLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] audiocheck");
        sb.AppendLine($"piper={paths.HasPiper} exe={paths.PiperExe} model={paths.PiperModel}");
        sb.AppendLine($"textbookDir={paths.TextbookDir} exists={Directory.Exists(paths.TextbookDir)}");
        try { Pronunciation.Load(paths.PronunciationFile); } catch { /* 诊断继续 */ }

        var words = new[]
        {
            "apple", "through", "strength", "rhythm", "interesting", "beautiful", "world", "three"
        }.Select(w => new WordEntry { Word = w }).ToList();

        var root = Path.Combine(Path.GetTempPath(), "cma_audiocheck_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            if (paths.HasPiper && paths.PiperModel is { } model)
            {
                var cfg = model + ".json";
                var engine = new PiperEngine(paths.PiperExe, model, File.Exists(cfg) ? cfg : null);
                try { sb.Append(CheckEngine("piper", engine, root, words)); }
                catch (Exception ex) { sb.AppendLine($"piper FAILED: {ex.Message}"); }
                finally { try { engine.Dispose(); } catch { } }
            }
            else
            {
                sb.AppendLine("piper 不可用（没有 piper.exe / 模型）");
            }

            {
                var engine = new SapiEngine();
                try { sb.Append(CheckEngine("sapi", engine, root, words)); }
                catch (Exception ex) { sb.AppendLine($"sapi FAILED: {ex.Message}"); }
                finally { try { engine.Dispose(); } catch { } }
            }
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }

        return sb.ToString();
    }

    private static string CheckEngine(string name, ITtsEngine engine, string cacheRoot, List<WordEntry> words)
    {
        var sb = new StringBuilder();
        sb.AppendLine();
        sb.AppendLine($"=== {name} · {engine.DisplayName} ===");

        var speech = new SpeechService(engine, cacheRoot, 1.0);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        speech.Prewarm(words);
        sw.Stop();
        sb.AppendLine($"prewarm {words.Count} words in {sw.ElapsedMilliseconds} ms");

        var dir = Path.Combine(cacheRoot, engine.Id.Replace(':', '_'));
        var files = Directory.Exists(dir)
            ? Directory.GetFiles(dir, "*.wav", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToList()
            : new List<string>();
        sb.AppendLine($"cached wavs={files.Count}");

        var allHead = true;
        var allTail = true;
        var allPeak = true;

        foreach (var f in files)
        {
            var info = Analyze(f);
            if (info is null)
            {
                sb.AppendLine($"  {Path.GetFileName(f)} UNREADABLE");
                allHead = allTail = allPeak = false;
                continue;
            }

            if (info.LeadMs < 60) allHead = false;
            if (info.TrailMs < 150) allTail = false;
            if (info.Peak > 0.97) allPeak = false;

            sb.AppendLine($"  {Path.GetFileName(f)} dur={info.DurationMs:F0}ms peak={info.Peak:F3} " +
                          $"lead={info.LeadMs:F0}ms trail={info.TrailMs:F0}ms " +
                          $"first5ms={info.First5Ms:F3} last5ms={info.Last5Ms:F3} clipped={info.Clipped}");
        }

        sb.AppendLine($"summary[{name}]: count={files.Count} headOk={allHead} tailOk={allTail} peakOk={allPeak}");
        return sb.ToString();
    }

    private sealed record WavInfo(double DurationMs, double Peak, double LeadMs, double TrailMs,
        double First5Ms, double Last5Ms, int Clipped);

    private static WavInfo? Analyze(string path)
    {
        try
        {
            var wav = File.ReadAllBytes(path);
            if (wav.Length < 44) return null;

            int channels = 1, rate = 0, bits = 0, offset = -1, len = 0;
            var pos = 12;
            while (pos + 8 <= wav.Length)
            {
                var id = Encoding.ASCII.GetString(wav, pos, 4);
                var size = BitConverter.ToInt32(wav, pos + 4);
                var body = pos + 8;
                if (size < 0) size = wav.Length - body;
                if (id == "fmt ")
                {
                    channels = BitConverter.ToInt16(wav, body + 2);
                    rate = BitConverter.ToInt32(wav, body + 4);
                    bits = BitConverter.ToInt16(wav, body + 14);
                }
                else if (id == "data")
                {
                    offset = body;
                    len = Math.Min(size, wav.Length - body);
                }

                var advance = size + (size & 1);
                if (advance <= 0) break;
                pos = body + advance;
            }

            if (offset < 0 || len <= 0 || bits != 16 || rate <= 0) return null;

            var total = len / 2 / channels;
            if (total <= 0) return null;

            var peak = 0.0;
            var clipped = 0;
            var first = -1;
            var last = -1;
            var first5 = 0.0;
            var last5 = 0.0;
            var fiveMs = Math.Max(1, rate * 5 / 1000);

            for (var i = 0; i < total; i++)
            {
                var framePeak = 0.0;
                for (var c = 0; c < channels; c++)
                {
                    var idx = offset + (i * channels + c) * 2;
                    var s = (short)(wav[idx] | (wav[idx + 1] << 8));
                    var a = Math.Abs(s) / 32768.0;
                    if (a > framePeak) framePeak = a;
                    if (Math.Abs(s) >= 32760) clipped++;
                }

                if (framePeak > peak) peak = framePeak;
                if (framePeak > 0.001)
                {
                    if (first < 0) first = i;
                    last = i;
                }

                if (i < fiveMs && framePeak > first5) first5 = framePeak;
                if (i >= total - fiveMs && framePeak > last5) last5 = framePeak;
            }

            if (first < 0) first = 0;
            if (last < 0) last = total - 1;

            return new WavInfo(
                total * 1000.0 / rate,
                peak,
                first * 1000.0 / rate,
                (total - 1 - last) * 1000.0 / rate,
                first5,
                last5,
                clipped);
        }
        catch
        {
            return null;
        }
    }
}

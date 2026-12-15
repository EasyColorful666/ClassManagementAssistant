using System.IO;
using System.Diagnostics;
using System.Text;

namespace ClassManagementAssistant.Services.Dictation;

/// <summary>
/// Piper 神经语音引擎（离线、自然、不机械）。
/// 通过 stdin 批量喂文本、--output_dir 批量出 wav，一次进程启动可合成整批词，速度远快于逐词调用。
/// </summary>
public sealed class PiperEngine : ITtsEngine
{
    private readonly string _exe;
    private readonly string _model;
    private readonly string? _config;

    public string Id { get; }
    public string DisplayName { get; }

    public PiperEngine(string exe, string model, string? config)
    {
        _exe = exe;
        _model = model;
        _config = config;
        Id = "piper:" + Path.GetFileNameWithoutExtension(model).ToLowerInvariant();
        DisplayName = $"Piper 神经语音（{Path.GetFileNameWithoutExtension(model)}）";
    }

    public IReadOnlyList<string> SynthesizeBatch(IReadOnlyList<string> texts, double lengthScale, string outDir)
    {
        if (texts.Count == 0) return Array.Empty<string>();

        var args = new StringBuilder();
        args.Append("--model \"").Append(_model).Append('"');
        if (!string.IsNullOrEmpty(_config) && File.Exists(_config))
            args.Append(" --config \"").Append(_config).Append('"');
        args.Append(" --output_dir \"").Append(outDir).Append('"');
        args.Append(" --length_scale ").Append(lengthScale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        args.Append(" --sentence_silence 0.25");
        // 稍微降低噪声参数：音色更稳、咬字更清楚，适合听写
        args.Append(" --noise_scale 0.5 --noise_w 0.6");

        var psi = new ProcessStartInfo
        {
            FileName = _exe,
            Arguments = args.ToString(),
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        psi.Environment["ESPEAK_DATA_PATH"] = Path.Combine(Path.GetDirectoryName(_exe)!, "espeak-ng-data");

        using var p = new Process { StartInfo = psi };
        var results = new List<string>();
        var err = new StringBuilder();

        p.OutputDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            var line = e.Data.Trim();
            if (line.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)) results.Add(line);
        };
        p.ErrorDataReceived += (_, e) => { if (e.Data is not null) err.AppendLine(e.Data); };

        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();

        try
        {
            foreach (var t in texts)
            {
                var line = t.Replace('\r', ' ').Replace('\n', ' ').Trim();
                if (line.Length == 0) line = " ";
                p.StandardInput.WriteLine(line);
            }
            p.StandardInput.Close();
        }
        catch (IOException)
        {
            // 进程提前退出时忽略写入异常，下面统一报错
        }

        if (!p.WaitForExit(120_000))
        {
            try { p.Kill(true); } catch { }
            throw new InvalidOperationException("Piper 合成超时（120 秒）。");
        }
        p.WaitForExit(); // 确保异步输出全部收完

        if (p.ExitCode != 0 || results.Count < texts.Count)
        {
            var detail = err.ToString().Trim();
            throw new InvalidOperationException(
                $"Piper 合成失败（退出码 {p.ExitCode}，期望 {texts.Count} 个音频，实得 {results.Count} 个）。{detail}");
        }

        return results;
    }

    public void Play(string wavPath) => AudioPlayer.Play(wavPath);

    public void Dispose() { }
}

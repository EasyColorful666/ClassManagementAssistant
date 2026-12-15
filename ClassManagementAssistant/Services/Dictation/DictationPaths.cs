using System;
using System.IO;
using System.Linq;

namespace ClassManagementAssistant.Services.Dictation;

/// <summary>
/// 听写功能用到的各个目录。
///
/// 和原版（独立控制台程序）的区别只在"从哪找资源"：
/// 这里以 exe 所在目录为根，教材在 <c>dictation/textbooks</c>，
/// Piper 引擎在 <c>piper/piper.exe</c>，语音模型在 <c>piper/voices</c>；
/// 语音缓存仍然放 LocalAppData，避免污染程序目录。
/// </summary>
public sealed class DictationPaths
{
    public string Root { get; private init; } = "";
    public string TextbookDir => Path.Combine(Root, "dictation", "textbooks");
    public string PronunciationFile => Path.Combine(Root, "dictation", "pronunciation.json");
    public string PiperExe { get; private init; } = "";
    public string VoiceDir { get; private init; } = "";
    public string CacheDir { get; private init; } = "";

    public bool HasPiper => !string.IsNullOrEmpty(PiperExe) && File.Exists(PiperExe);

    /// <summary>优先 lessac（清晰、中性美音），其次任意一个。</summary>
    public string? PiperModel
    {
        get
        {
            if (!Directory.Exists(VoiceDir)) return null;
            var files = Directory.GetFiles(VoiceDir, "*.onnx");
            if (files.Length == 0) return null;
            return files.FirstOrDefault(f => Path.GetFileName(f).Contains("lessac", StringComparison.OrdinalIgnoreCase))
                   ?? files.OrderBy(f => f.Length).First();
        }
    }

    public static DictationPaths Discover()
    {
        var root = AppContext.BaseDirectory;

        // Piper 引擎目录：新布局 piper/ 优先，兼容原版的 tools/piper/
        var piperExe = "";
        foreach (var dir in new[]
                 {
                     Path.Combine(root, "piper"),
                     Path.Combine(root, "tools", "piper")
                 })
        {
            var exe = Path.Combine(dir, "piper.exe");
            if (File.Exists(exe)) { piperExe = exe; break; }
        }

        // 语音模型目录：piper/voices 优先，其次根目录 voices
        var voiceDir = Path.Combine(root, "piper", "voices");
        if (!Directory.Exists(voiceDir) || Directory.GetFiles(voiceDir, "*.onnx").Length == 0)
        {
            var alt = Path.Combine(root, "voices");
            if (Directory.Exists(alt) && Directory.GetFiles(alt, "*.onnx").Length > 0) voiceDir = alt;
        }

        var cache = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClassManagementAssistant", "dictation-cache");
        Directory.CreateDirectory(cache);

        return new DictationPaths
        {
            Root = root,
            PiperExe = piperExe,
            VoiceDir = voiceDir,
            CacheDir = cache
        };
    }
}

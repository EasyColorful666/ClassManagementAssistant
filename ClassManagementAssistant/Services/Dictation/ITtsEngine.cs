namespace ClassManagementAssistant.Services.Dictation;

/// <summary>语音引擎抽象：只要能"把一段文本合成成 wav 文件"就算合格。</summary>
public interface ITtsEngine : IDisposable
{
    /// <summary>用于语音缓存目录区分的唯一标识。</summary>
    string Id { get; }
    /// <summary>展示给用户看的名字。</summary>
    string DisplayName { get; }

    /// <summary>
    /// 批量合成。返回的 wav 路径顺序与 texts 一一对应。
    /// outDir 由调用方创建并负责清理。
    /// </summary>
    IReadOnlyList<string> SynthesizeBatch(IReadOnlyList<string> texts, double lengthScale, string outDir);

    /// <summary>同步播放一个 wav 文件（播完才返回）。</summary>
    void Play(string wavPath);
}

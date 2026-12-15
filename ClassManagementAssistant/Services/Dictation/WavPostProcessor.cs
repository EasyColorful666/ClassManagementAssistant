using System;
using System.IO;

namespace ClassManagementAssistant.Services.Dictation;

/// <summary>
/// 听写音频后处理：统一裁掉首尾多余静音、补上固定的头尾静音、做淡入淡出、峰值归一化。
///
/// 解决两个听感问题：
///  1) Piper 部分单词从第 0 个采样点就直接出声，播放设备启动的瞬间会把词头"吃掉"；
///  2) 尾部几乎没有留白（SAPI 尤其明显），最后一个音还没收完就切掉，听着像被截断。
/// 另外 Piper 输出峰值经常顶到 1.0，归一化到 0.92 留一点余量，避免削波发糊。
/// 只处理 PCM 8/16bit；其他格式保持原样。
/// </summary>
public static class WavPostProcessor
{
    /// <summary>词头固定留白（毫秒）</summary>
    public const int HeadSilenceMs = 120;

    /// <summary>词尾固定留白（毫秒）</summary>
    public const int TailSilenceMs = 280;

    /// <summary>归一化目标峰值（-0.7 dBFS 左右）</summary>
    public const double TargetPeak = 0.92;

    private const double TrimThreshold = 0.003;   // 约 -50 dBFS，以下的当静音裁掉
    private const int FadeInMs = 6;
    private const int FadeOutMs = 18;
    private const double MaxGain = 3.0;

    /// <summary>
    /// 就地处理一个 wav 文件。格式不支持或文件损坏时返回 false，不改动文件。
    /// </summary>
    public static bool ProcessFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return false;

        var original = File.ReadAllBytes(path);
        var processed = Process(original);
        if (processed is null) return false;

        File.WriteAllBytes(path, processed);
        return true;
    }

    /// <summary>
    /// 处理整段 wav 字节，返回处理后的 wav；不是 PCM 8/16bit 或数据损坏时返回 null。
    /// </summary>
    public static byte[]? Process(byte[] wav)
    {
        if (wav is null || wav.Length < 44) return null;
        if (wav[0] != 'R' || wav[1] != 'I' || wav[2] != 'F' || wav[3] != 'F') return null;
        if (wav[8] != 'W' || wav[9] != 'A' || wav[10] != 'V' || wav[11] != 'E') return null;

        int channels = 0, sampleRate = 0, bits = 0, format = 0;
        int dataOffset = -1, dataLength = 0;

        var pos = 12;
        while (pos + 8 <= wav.Length)
        {
            var id = System.Text.Encoding.ASCII.GetString(wav, pos, 4);
            var size = BitConverter.ToInt32(wav, pos + 4);
            var body = pos + 8;
            if (size < 0) size = wav.Length - body;

            if (id == "fmt ")
            {
                if (body + 16 > wav.Length) return null;
                format = BitConverter.ToInt16(wav, body);
                channels = BitConverter.ToInt16(wav, body + 2);
                sampleRate = BitConverter.ToInt32(wav, body + 4);
                bits = BitConverter.ToInt16(wav, body + 14);

                // WAVE_FORMAT_EXTENSIBLE：真实格式在 SubFormat GUID 的前两个字节
                if (format == 0xFFFE && size >= 40 && body + 26 <= wav.Length)
                    format = BitConverter.ToInt16(wav, body + 24);
            }
            else if (id == "data")
            {
                dataOffset = body;
                dataLength = Math.Min(size, wav.Length - body);
            }

            var advance = size + (size & 1);   // 块按偶数字节对齐
            if (advance <= 0) break;
            pos = body + advance;
        }

        if (format != 1 || bits is not (8 or 16)) return null;
        if (channels < 1 || channels > 2 || sampleRate < 8000 || sampleRate > 96000) return null;
        if (dataOffset < 0 || dataLength <= 0) return null;

        var bytesPerSample = bits / 8;
        var bytesPerFrame = bytesPerSample * channels;
        var frames = dataLength / bytesPerFrame;
        if (frames <= 0) return null;

        // 解成 float，-1..1
        var samples = new float[frames * channels];
        var src = dataOffset;
        for (var i = 0; i < samples.Length; i++)
        {
            if (bits == 16)
            {
                var v = (short)(wav[src] | (wav[src + 1] << 8));
                samples[i] = v / 32768f;
                src += 2;
            }
            else
            {
                samples[i] = (wav[src] - 128) / 128f;
                src += 1;
            }
        }

        // 定位有效语音的首尾帧
        var first = -1;
        var last = -1;
        for (var f = 0; f < frames; f++)
        {
            var loud = false;
            for (var c = 0; c < channels; c++)
            {
                if (Math.Abs(samples[f * channels + c]) > TrimThreshold) { loud = true; break; }
            }

            if (!loud) continue;
            if (first < 0) first = f;
            last = f;
        }

        // 整段近乎无声：只补头尾留白，不做归一化放大底噪
        if (first < 0)
        {
            first = 0;
            last = frames - 1;
        }

        var speechFrames = last - first + 1;

        // 峰值归一化（只降不猛提，最多放 3 倍）
        var peak = 0f;
        for (var f = first; f <= last; f++)
        {
            for (var c = 0; c < channels; c++)
            {
                var a = Math.Abs(samples[f * channels + c]);
                if (a > peak) peak = a;
            }
        }

        var gain = 1.0;
        if (peak > 0.0001f)
            gain = Math.Clamp(TargetPeak / peak, 0.05, MaxGain);

        var headFrames = sampleRate * HeadSilenceMs / 1000;
        var tailFrames = sampleRate * TailSilenceMs / 1000;
        var fadeIn = Math.Max(1, sampleRate * FadeInMs / 1000);
        var fadeOut = Math.Max(1, sampleRate * FadeOutMs / 1000);

        var outFrames = headFrames + speechFrames + tailFrames;
        var outPcm = new byte[outFrames * bytesPerFrame];
        var dst = headFrames * bytesPerFrame;

        for (var i = 0; i < speechFrames; i++)
        {
            var fade = 1.0;
            if (i < fadeIn) fade = (double)i / fadeIn;
            else if (i >= speechFrames - fadeOut) fade = (double)(speechFrames - 1 - i) / fadeOut;
            if (fade < 0) fade = 0;

            for (var c = 0; c < channels; c++)
            {
                var v = samples[(first + i) * channels + c] * gain * fade;
                if (v > 1f) v = 1f;
                else if (v < -1f) v = -1f;

                if (bits == 16)
                {
                    var s = (short)Math.Round(v * 32767.0);
                    outPcm[dst++] = (byte)(s & 0xFF);
                    outPcm[dst++] = (byte)((s >> 8) & 0xFF);
                }
                else
                {
                    var b = (int)Math.Round(v * 127.0) + 128;
                    outPcm[dst++] = (byte)Math.Clamp(b, 0, 255);
                }
            }
        }

        // 写标准 44 字节头 + 数据
        var result = new byte[44 + outPcm.Length];
        WriteAscii(result, 0, "RIFF");
        WriteInt32(result, 4, 36 + outPcm.Length);
        WriteAscii(result, 8, "WAVE");
        WriteAscii(result, 12, "fmt ");
        WriteInt32(result, 16, 16);
        WriteInt16(result, 20, 1);
        WriteInt16(result, 22, channels);
        WriteInt32(result, 24, sampleRate);
        WriteInt32(result, 28, sampleRate * bytesPerFrame);
        WriteInt16(result, 32, bytesPerFrame);
        WriteInt16(result, 34, bits);
        WriteAscii(result, 36, "data");
        WriteInt32(result, 40, outPcm.Length);
        Buffer.BlockCopy(outPcm, 0, result, 44, outPcm.Length);
        return result;
    }

    private static void WriteAscii(byte[] buf, int offset, string text)
    {
        for (var i = 0; i < text.Length; i++) buf[offset + i] = (byte)text[i];
    }

    private static void WriteInt32(byte[] buf, int offset, int value)
    {
        buf[offset] = (byte)(value & 0xFF);
        buf[offset + 1] = (byte)((value >> 8) & 0xFF);
        buf[offset + 2] = (byte)((value >> 16) & 0xFF);
        buf[offset + 3] = (byte)((value >> 24) & 0xFF);
    }

    private static void WriteInt16(byte[] buf, int offset, int value)
    {
        buf[offset] = (byte)(value & 0xFF);
        buf[offset + 1] = (byte)((value >> 8) & 0xFF);
    }
}

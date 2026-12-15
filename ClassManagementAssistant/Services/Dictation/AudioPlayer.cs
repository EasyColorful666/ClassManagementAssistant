using System.IO;
using System.Runtime.InteropServices;

namespace ClassManagementAssistant.Services.Dictation;

/// <summary>用 winmm 的 PlaySound 同步播放 wav，简单可靠，不占用额外线程。</summary>
internal static class AudioPlayer
{
    private const uint SND_FILENAME = 0x00020000;
    private const uint SND_SYNC = 0x0000;
    private const uint SND_NODEFAULT = 0x0002;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool PlaySound(string? pszSound, IntPtr hmod, uint fdwSound);

    public static void Play(string wavPath)
    {
        if (!File.Exists(wavPath)) return;
        PlaySound(wavPath, IntPtr.Zero, SND_FILENAME | SND_SYNC | SND_NODEFAULT);
    }

    public static void Stop() => PlaySound(null, IntPtr.Zero, SND_SYNC);
}

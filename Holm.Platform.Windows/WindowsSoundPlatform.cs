// Modified for Holm Local by mschr703 (2026).
using System;
using System.IO;
using System.Runtime.InteropServices;
using Holm.Platform;

namespace Holm.Platform.Windows;

/// <summary>
/// The WPF app's sounds without WPF: winmm's PlaySound in place of SoundPlayer, MessageBeep in place of SystemSounds.
/// </summary>
public sealed class WindowsSoundPlatform : ISoundPlatform
{
    const uint SND_ASYNC = 0x0001, SND_NODEFAULT = 0x0002, SND_FILENAME = 0x00020000;
    const uint MB_ICONEXCLAMATION = 0x30;

    public void PlayAlarm()
    {
        try
        {
            string wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav");
            if (File.Exists(wav) && PlaySound(wav, IntPtr.Zero, SND_FILENAME | SND_ASYNC | SND_NODEFAULT)) return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DllNotFoundException) { }
        MessageBeep(MB_ICONEXCLAMATION);
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "PlaySoundW")] static extern bool PlaySound(string sound, IntPtr module, uint flags);
    [DllImport("user32.dll")] static extern bool MessageBeep(uint type);
}

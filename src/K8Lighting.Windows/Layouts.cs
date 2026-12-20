// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using K8Lighting.Core;

namespace K8Lighting.Windows;

/// <summary>
/// Watches the keyboard layout of the window in focus. It only asks Windows
/// which layout is active; it never reads or hooks keystrokes.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class LayoutMonitor : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(80);
    private readonly Timer _timer;
    private nint _last;
    private int _busy;

    /// <summary>Raised on a thread-pool thread with the new language and its HKL.</summary>
    public event Action<Lang, nint>? Changed;

    public LayoutMonitor() => _timer = new Timer(_ => Poll(), null, Timeout.Infinite, Timeout.Infinite);

    public void Start() => _timer.Change(TimeSpan.Zero, Interval);

    /// <summary>The active layout now, or 0 when it cannot be told.</summary>
    public static nint Current()
    {
        nint window = LayoutNative.GetForegroundWindow();
        if (window == 0) return 0;
        uint thread = LayoutNative.GetWindowThreadProcessId(window, out _);
        if (thread == 0) return 0;
        var info = new LayoutNative.GuiThreadInfo { Size = (uint)Marshal.SizeOf<LayoutNative.GuiThreadInfo>() };
        if (LayoutNative.GetGUIThreadInfo(thread, ref info) && info.Focus != 0)
        {
            uint focused = LayoutNative.GetWindowThreadProcessId(info.Focus, out _);
            if (focused != 0) thread = focused;
        }
        return LayoutNative.GetKeyboardLayout(thread);
    }

    private void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            nint hkl = Current();
            if (hkl == 0 || hkl == _last) return;
            _last = hkl;
            // Layouts other than EN/RU/UA leave the keyboard as it is.
            if (Languages.FromHkl(hkl) is Lang lang) Changed?.Invoke(lang, hkl);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }

    public void Dispose() => _timer.Dispose();
}

/// <summary>Which keys type letters in an installed Windows layout.</summary>
[SupportedOSPlatform("windows")]
public static class WindowsLetters
{
    /// <summary>
    /// Letters of <paramref name="lang"/> from <paramref name="hkl"/> if given,
    /// else from the first installed layout of that language, else the standard layout.
    /// </summary>
    public static LetterLayout Resolve(Lang lang, nint hkl = 0)
    {
        if (hkl == 0 || Languages.FromHkl(hkl) != lang) hkl = Installed().FirstOrDefault(h => Languages.FromHkl(h) == lang);
        if (hkl == 0) return LetterLayout.Standard(lang);
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Key key in KeyMap.Keys)
        {
            if (key.ScanCode is not ushort scan || scan >= 0x80) continue;
            string text = Translate(scan, hkl);
            if (LetterLayout.IsLetterText(text)) labels[key.Id] = text.ToUpperInvariant();
        }
        // A layout that yields almost no letters was not translated; fall back.
        return labels.Count >= 20 ? new LetterLayout(lang, labels) : LetterLayout.Standard(lang);
    }

    public static IReadOnlyList<nint> Installed()
    {
        int count = LayoutNative.GetKeyboardLayoutList(0, null);
        if (count <= 0 || count > 256) return [];
        var list = new nint[count];
        count = LayoutNative.GetKeyboardLayoutList(count, list);
        return list.Take(Math.Max(count, 0)).ToArray();
    }

    private static unsafe string Translate(uint scan, nint hkl)
    {
        uint vk = LayoutNative.MapVirtualKeyExW(scan, 3, hkl);
        if (vk is 0 or > 255) return "";
        byte* state = stackalloc byte[256];
        new Span<byte>(state, 256).Clear();
        char* buffer = stackalloc char[8];
        // Flag 4: do not change the keyboard state (no dead-key side effects).
        int length = LayoutNative.ToUnicodeEx(vk, scan, state, buffer, 8, 4, hkl);
        return length is > 0 and <= 8 ? new string(buffer, 0, length) : "";
    }
}

[SupportedOSPlatform("windows")]
internal static partial class LayoutNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct GuiThreadInfo
    {
        public uint Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    [LibraryImport("user32.dll")]
    public static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(nint window, out uint processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);

    [LibraryImport("user32.dll")]
    public static partial nint GetKeyboardLayout(uint thread);

    [LibraryImport("user32.dll")]
    public static partial int GetKeyboardLayoutList(int count, [Out] nint[]? list);

    [LibraryImport("user32.dll")]
    public static partial uint MapVirtualKeyExW(uint code, uint mapType, nint hkl);

    [LibraryImport("user32.dll")]
    public static unsafe partial int ToUnicodeEx(uint vk, uint scan, byte* keyState, char* buffer, int capacity,
        uint flags, nint hkl);
}

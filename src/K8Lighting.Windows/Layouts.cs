// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using K8Lighting.Core;

namespace K8Lighting.Windows;

/// <summary>
/// Watches the window in focus: its keyboard layout and its program. It only asks
/// Windows which layout is active and which program owns the window; it never
/// reads or hooks keystrokes.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class LayoutMonitor : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(80);
    private static readonly Lock ConsoleLock = new();
    private readonly Timer _timer;
    private nint _last;
    private nint _lastWindow;
    private string? _lastApp;
    private int _busy;

    /// <summary>Raised on a thread-pool thread with the new language and its HKL.</summary>
    public event Action<Lang, nint>? Changed;

    /// <summary>Raised on a thread-pool thread with the file name of the program in the foreground (null: unknown).</summary>
    public event Action<string?>? AppChanged;

    public LayoutMonitor() => _timer = new Timer(_ => Poll(), null, Timeout.Infinite, Timeout.Infinite);

    public void Start() => _timer.Change(TimeSpan.Zero, Interval);

    /// <summary>The active layout now, or 0 when it cannot be told.</summary>
    public static nint Current()
    {
        nint window = LayoutNative.GetForegroundWindow();
        if (window == 0) return 0;
        uint thread = LayoutNative.GetWindowThreadProcessId(window, out uint process);
        if (thread == 0) return 0;
        // Console windows (conhost) do not report their layout through their thread.
        if (IsConsole(window) && ConsoleLayout(process) is nint console and not 0) return console;
        var info = new LayoutNative.GuiThreadInfo { Size = (uint)Marshal.SizeOf<LayoutNative.GuiThreadInfo>() };
        if (LayoutNative.GetGUIThreadInfo(thread, ref info) && info.Focus != 0)
        {
            uint focused = LayoutNative.GetWindowThreadProcessId(info.Focus, out _);
            if (focused != 0) thread = focused;
        }
        return LayoutNative.GetKeyboardLayout(thread);
    }

    private static unsafe bool IsConsole(nint window)
    {
        char* name = stackalloc char[64];
        int length = LayoutNative.GetClassNameW(window, name, 64);
        return length > 0 && new string(name, 0, length) == "ConsoleWindowClass";
    }

    /// <summary>The layout of a console, read by attaching to it for a moment; 0 when that fails.</summary>
    private static unsafe nint ConsoleLayout(uint process)
    {
        lock (ConsoleLock)
        {
            // While attached, Ctrl+C in that console must not end this process.
            LayoutNative.SetConsoleCtrlHandler(0, true);
            if (process == 0 || !LayoutNative.AttachConsole(process)) return 0;
            try
            {
                char* klid = stackalloc char[9];
                if (!LayoutNative.GetConsoleKeyboardLayoutNameW(klid)) return 0;
                if (!uint.TryParse(new string(klid, 0, 8), System.Globalization.NumberStyles.AllowHexSpecifier,
                        System.Globalization.CultureInfo.InvariantCulture, out uint id)) return 0;
                uint language = id & 0xFFFF;
                // Prefer the installed HKL of that language so letters can be read from it.
                nint hkl = WindowsLetters.Installed().FirstOrDefault(h => ((ulong)h & 0xFFFF) == language);
                return hkl != 0 ? hkl : (nint)(language | (language << 16));
            }
            finally
            {
                LayoutNative.FreeConsole();
            }
        }
    }

    /// <summary>The file name of the program that owns the foreground window, e.g. "game.exe".</summary>
    public static string? ForegroundApp()
    {
        nint window = LayoutNative.GetForegroundWindow();
        return window == 0 ? null : AppOf(window);
    }

    private static unsafe string? AppOf(nint window)
    {
        LayoutNative.GetWindowThreadProcessId(window, out uint process);
        if (process == 0) return null;
        nint handle = LayoutNative.OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, process);
        if (handle == 0) return null;
        try
        {
            char* path = stackalloc char[1024];
            uint size = 1024;
            return LayoutNative.QueryFullProcessImageNameW(handle, 0, path, ref size) && size > 0
                ? ProfileStore.FileName(new string(path, 0, (int)size)) : null;
        }
        finally
        {
            LayoutNative.CloseHandle(handle);
        }
    }

    private void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            nint window = LayoutNative.GetForegroundWindow();
            if (window != _lastWindow)
            {
                _lastWindow = window;
                string? app = window == 0 ? null : AppOf(window);
                if (!string.Equals(app, _lastApp, StringComparison.OrdinalIgnoreCase))
                {
                    _lastApp = app;
                    AppChanged?.Invoke(app);
                }
            }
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
    public static unsafe partial int GetClassNameW(nint window, char* name, int capacity);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AttachConsole(uint process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool FreeConsole();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetConsoleCtrlHandler(nint handler, [MarshalAs(UnmanagedType.Bool)] bool add);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool GetConsoleKeyboardLayoutNameW(char* name);

    [LibraryImport("kernel32.dll")]
    public static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool QueryFullProcessImageNameW(nint process, uint flags, char* name, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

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

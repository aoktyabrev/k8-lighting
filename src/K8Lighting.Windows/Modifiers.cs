// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Runtime.InteropServices;
using K8Lighting.Core;

namespace K8Lighting.Windows;

/// <summary>
/// Which modifier keys are held now. Only Ctrl, Alt, Shift and Win are asked
/// about; no other key is read, hooked or recorded.
/// </summary>
public static partial class ModifierState
{
    private const int VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12, VkLWin = 0x5B, VkRWin = 0x5C;

    public static Mods Held()
    {
        Mods mods = Mods.None;
        if (Down(VkControl)) mods |= Mods.Ctrl;
        if (Down(VkMenu)) mods |= Mods.Alt;
        if (Down(VkShift)) mods |= Mods.Shift;
        if (Down(VkLWin) || Down(VkRWin)) mods |= Mods.Win;
        return mods;
    }

    private static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int vKey);
}

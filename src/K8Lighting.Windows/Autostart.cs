// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace K8Lighting.Windows;

/// <summary>Start with Windows through the current user's Run key; no administrator rights.</summary>
[SupportedOSPlatform("windows")]
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "K8Lighting";

    public static string Command(string exe) => $"\"{exe}\" --minimized";

    public static bool IsEnabled(string exe)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string value && string.Equals(value, Command(exe), StringComparison.OrdinalIgnoreCase);
    }

    public static void Set(string exe, bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(ValueName, Command(exe));
        else key.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}

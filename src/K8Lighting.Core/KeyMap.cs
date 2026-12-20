// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Collections.ObjectModel;
using System.Text.Json;

namespace K8Lighting.Core;

/// <summary>Colour groups shown in the editor. Letters are decided per language.</summary>
public enum KeyGroup { Letters, Numbers, Symbols, Function, Modifiers, Navigation, Special, Space }

/// <param name="Id">Stable key id (W3C code names, e.g. KeyQ, BracketLeft).</param>
/// <param name="Led">Firmware LED index 0..86.</param>
/// <param name="ScanCode">PC Set-1 scan code (extended keys as 0xE0xx), null for Fn/Backlight.</param>
/// <param name="LedX">Firmware LED x coordinate, used to verify the device.</param>
/// <param name="LedY">Firmware LED y coordinate, used to verify the device.</param>
/// <param name="X">Keycap position in key units.</param>
/// <param name="Y">Keycap position in key units.</param>
public sealed record Key(string Id, string Name, int Led, ushort? ScanCode, KeyGroup Group,
    byte LedX, byte LedY, double X, double Y, double Width, double Height);

/// <summary>The original Keychron K8 RGB ANSI: 87 keys, one LED per key.</summary>
public static class KeyMap
{
    public const int Count = 87;

    public static ReadOnlyCollection<Key> Keys { get; } = Load();

    private static readonly Dictionary<string, Key> ById = Keys.ToDictionary(k => k.Id, StringComparer.Ordinal);

    public static Key Get(string id) => ById[id];

    public static bool TryGet(string id, out Key key) => ById.TryGetValue(id, out key!);

    private sealed record LedEntry(string Id, string Name, int LedIndex, int? ScanCode, string BaseGroup, int X, int Y);
    private sealed record CapEntry(string Id, double X, double Y, double Width, double Height);

    private static ReadOnlyCollection<Key> Load()
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        LedEntry[] leds = Read<LedEntry[]>("K8Lighting.Leds", options);
        Dictionary<string, CapEntry> caps = Read<CapEntry[]>("K8Lighting.Keycaps", options)
            .ToDictionary(c => c.Id, StringComparer.Ordinal);
        if (leds.Length != Count || caps.Count != Count ||
            !leds.Select(l => l.LedIndex).SequenceEqual(Enumerable.Range(0, Count)))
            throw new InvalidDataException("The K8 key map must list 87 LEDs in order.");
        var keys = leds.Select(l =>
        {
            CapEntry cap = caps.TryGetValue(l.Id, out CapEntry? c) ? c : throw new InvalidDataException($"No keycap for {l.Id}.");
            KeyGroup group = (l.Id, l.BaseGroup) switch
            {
                ("Space", _) => KeyGroup.Space,
                (_, "LettersSpace") => KeyGroup.Letters,
                (_, "Numbers") => KeyGroup.Numbers,
                (_, "Symbols") => KeyGroup.Symbols,
                (_, "Function") => KeyGroup.Function,
                (_, "Modifiers") => KeyGroup.Modifiers,
                (_, "Navigation") => KeyGroup.Navigation,
                (_, "Actions") => KeyGroup.Special,
                _ => throw new InvalidDataException($"Unknown group {l.BaseGroup}."),
            };
            if (l.X is < 0 or > 255 || l.Y is < 0 or > 255) throw new InvalidDataException("LED coordinates out of range.");
            return new Key(l.Id, l.Name, l.LedIndex, l.ScanCode is int s ? (ushort)s : null, group,
                (byte)l.X, (byte)l.Y, cap.X, cap.Y, cap.Width, cap.Height);
        }).ToArray();
        if (keys.Select(k => k.Id).Distinct(StringComparer.Ordinal).Count() != Count)
            throw new InvalidDataException("Duplicate key id.");
        return Array.AsReadOnly(keys);
    }

    private static T Read<T>(string resource, JsonSerializerOptions options)
    {
        using Stream stream = typeof(KeyMap).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidDataException($"Missing resource {resource}.");
        return JsonSerializer.Deserialize<T>(stream, options) ?? throw new InvalidDataException($"Empty resource {resource}.");
    }
}

// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
namespace K8Lighting.Core;

/// <summary>A starting profile for a game, with the program files it usually runs as.</summary>
public sealed record GameTemplate(string Id, string Name, IReadOnlyList<string> Programs, Func<string, Profile> Build);

/// <summary>
/// Game profiles to start from. They follow the games' default key bindings;
/// every key stays editable. Colours: movement red, actions orange, items and
/// use yellow, slots cyan, function keys magenta, the rest dark blue.
/// </summary>
public static class GameTemplates
{
    private static readonly Rgb Red = new(0xFF, 0x00, 0x00);
    private static readonly Rgb Orange = new(0xFF, 0x80, 0x00);
    private static readonly Rgb Yellow = new(0xFF, 0xFF, 0x00);
    private static readonly Rgb Cyan = new(0x00, 0xFF, 0xFF);
    private static readonly Rgb Green = new(0x00, 0xFF, 0x00);
    private static readonly Rgb Magenta = new(0xFF, 0x00, 0xFF);
    private static readonly Rgb Dim = new(0x00, 0x00, 0x80);

    public static IReadOnlyList<GameTemplate> All { get; } =
    [
        new("wasd", "WASD", [], Wasd),
        new("minecraft", "Minecraft", ["javaw.exe", "Minecraft.Windows.exe"], Minecraft),
        new("half-life", "Half-Life", ["hl2.exe", "hl.exe"], HalfLife),
    ];

    private static Profile Base(string name)
    {
        var p = new Profile { Name = name, Brightness = 200 };
        foreach (KeyGroup g in p.Groups.Keys.ToList()) p.Groups[g] = Dim;
        // While playing: no letter effects, but Esc still tells the language and Caps Lock shows.
        p.Language.ExtendLetters = false;
        p.Language.FlashEnabled = false;
        p.Language.Caps = CapsIndication.Key;
        p.Hints = false;
        return p;
    }

    private static void Paint(Profile p, Rgb color, params string[] keys)
    {
        foreach (string id in keys) p.Keys[id] = color;
    }

    private static Profile Wasd(string name)
    {
        Profile p = Base(name);
        p.Groups[KeyGroup.Space] = Orange;
        Paint(p, Red, "KeyW", "KeyA", "KeyS", "KeyD");
        Paint(p, Orange, "KeyQ", "KeyE", "KeyR", "KeyF", "KeyC", "KeyG", "Tab", "ShiftLeft", "ControlLeft");
        Paint(p, Yellow, "Digit1", "Digit2", "Digit3", "Digit4", "Digit5");
        return p;
    }

    /// <summary>Minecraft (Java and Bedrock) default controls.</summary>
    private static Profile Minecraft(string name)
    {
        Profile p = Base(name);
        p.Groups[KeyGroup.Space] = Orange;                                   // jump
        Paint(p, Red, "KeyW", "KeyA", "KeyS", "KeyD");                       // move
        Paint(p, Orange, "ShiftLeft", "ControlLeft");                        // sneak, sprint
        Paint(p, Yellow, "KeyE", "KeyQ", "KeyF", "Tab", "KeyL");             // inventory, drop, offhand, players, advancements
        Paint(p, Green, "KeyT", "Slash");                                    // chat, command
        Paint(p, Cyan, "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9"); // hotbar
        Paint(p, Magenta, "F1", "F2", "F3", "F5", "F11");                    // HUD, screenshot, debug, view, full screen
        return p;
    }

    /// <summary>Half-Life 2 default controls; F7 is the Half-Life 1 quick load.</summary>
    private static Profile HalfLife(string name)
    {
        Profile p = Base(name);
        p.Groups[KeyGroup.Space] = Orange;                                   // jump
        Paint(p, Red, "KeyW", "KeyA", "KeyS", "KeyD");                       // move
        Paint(p, Orange, "ControlLeft", "ShiftLeft");                        // duck, sprint
        Paint(p, Yellow, "KeyE", "KeyR", "KeyF", "KeyQ", "KeyZ", "KeyG");    // use, reload, flashlight, last weapon, zoom, throw
        Paint(p, Cyan, "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6"); // weapon slots
        Paint(p, Magenta, "F6", "F7", "F9");                                 // quick save, quick load (HL1), quick load (HL2)
        return p;
    }
}

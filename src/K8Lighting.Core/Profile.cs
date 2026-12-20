// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
namespace K8Lighting.Core;

/// <summary>How the keyboard shows the active input language.</summary>
public sealed class LanguageStyle
{
    /// <summary>Paint every key that types a letter in this language with the Letters colour.</summary>
    public bool ExtendLetters { get; set; } = true;

    /// <summary>Light one key in the language colour.</summary>
    public bool IndicatorEnabled { get; set; } = true;
    public string IndicatorKey { get; set; } = "Escape";

    /// <summary>Flash the language's letter keys once in the language colour on a switch.</summary>
    public bool FlashEnabled { get; set; } = true;
    public int FlashMs { get; set; } = 450;

    public Dictionary<Lang, Rgb> Colors { get; set; } = new()
    {
        [Lang.En] = new(0x00, 0xFF, 0x00),
        [Lang.Ru] = new(0xFF, 0x00, 0x00),
        [Lang.Ua] = new(0xFF, 0xC0, 0x00),
    };

    public const int MinFlashMs = 150, MaxFlashMs = 2000;

    public LanguageStyle Clone() => new()
    {
        ExtendLetters = ExtendLetters, IndicatorEnabled = IndicatorEnabled, IndicatorKey = IndicatorKey,
        FlashEnabled = FlashEnabled, FlashMs = FlashMs, Colors = new(Colors),
    };
}

/// <summary>A static per-key lighting profile kept on the computer.</summary>
public sealed class Profile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Profile";

    /// <summary>Firmware brightness (HSV value) 0..255 applied to every key.</summary>
    public byte Brightness { get; set; } = 200;

    public Dictionary<KeyGroup, Rgb> Groups { get; set; } = DefaultGroups();

    /// <summary>Per-key colours that replace the group colour.</summary>
    public Dictionary<string, Rgb> Keys { get; set; } = new(StringComparer.Ordinal);

    public LanguageStyle Language { get; set; } = new();

    /// <summary>
    /// For a built-in profile, the version of its factory colours; 0 for user
    /// profiles and for built-ins saved before versions were recorded.
    /// </summary>
    public int Preset { get; set; }

    /// <summary>
    /// Version of the built-in colours. 2: one- and two-channel colours only,
    /// no white (white and pastels flicker on the K8 LED scan).
    /// </summary>
    public const int CurrentPreset = 2;

    /// <summary>
    /// Defaults use one or two LED channels only: white and pastel colours light all
    /// three channels in different scan slots and flicker on the K8 (see <see cref="ColorQuality"/>).
    /// </summary>
    public static Dictionary<KeyGroup, Rgb> DefaultGroups() => new()
    {
        [KeyGroup.Letters] = new(0x00, 0x80, 0xFF),
        [KeyGroup.Numbers] = new(0x00, 0xFF, 0xFF),
        [KeyGroup.Symbols] = new(0x00, 0xFF, 0xFF),
        [KeyGroup.Function] = new(0x80, 0x00, 0xFF),
        [KeyGroup.Modifiers] = new(0x00, 0x00, 0xFF),
        [KeyGroup.Navigation] = new(0x80, 0x00, 0xFF),
        [KeyGroup.Special] = new(0xFF, 0x00, 0xFF),
        [KeyGroup.Space] = new(0x00, 0x80, 0xFF),
    };

    public Profile Clone(bool newId = false) => new()
    {
        Id = newId ? Guid.NewGuid().ToString("N") : Id,
        Name = Name, Brightness = Brightness, Groups = new(Groups),
        Keys = new(Keys, StringComparer.Ordinal), Language = Language.Clone(),
        Preset = newId ? 0 : Preset,
    };

    /// <summary>
    /// Replaces the colours and settings of a built-in profile saved with older
    /// factory colours by the current ones. Returns true when it changed the profile.
    /// User profiles (including copies of built-ins) are never touched.
    /// </summary>
    public bool UpgradeBuiltIn()
    {
        if (Preset >= CurrentPreset || BuiltIn(Id) is not Profile factory) return false;
        ResetTo(factory);
        return true;
    }

    /// <summary>Takes every setting of <paramref name="factory"/> except the identity and name.</summary>
    public void ResetTo(Profile factory)
    {
        Brightness = factory.Brightness;
        Groups = new(factory.Groups);
        Keys = new(factory.Keys, StringComparer.Ordinal);
        Language = factory.Language.Clone();
        Preset = factory.Preset;
    }

    /// <summary>Repairs missing entries and rejects values the editor cannot represent.</summary>
    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(Id) || Id.Length > 64 || !Id.All(char.IsAsciiLetterOrDigit))
            Id = Guid.NewGuid().ToString("N");
        Name = string.IsNullOrWhiteSpace(Name) ? "Profile" : Name.Trim();
        if (Name.Length > 60) Name = Name[..60];
        Groups ??= [];
        foreach (var (group, color) in DefaultGroups()) Groups.TryAdd(group, color);
        Keys = (Keys ?? []).Where(p => KeyMap.TryGet(p.Key, out _))
            .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        Language ??= new();
        Language.Colors ??= [];
        foreach (var (lang, color) in new LanguageStyle().Colors) Language.Colors.TryAdd(lang, color);
        if (!KeyMap.TryGet(Language.IndicatorKey ?? "", out _)) Language.IndicatorKey = "Escape";
        Language.FlashMs = Math.Clamp(Language.FlashMs, LanguageStyle.MinFlashMs, LanguageStyle.MaxFlashMs);
    }

    public static IReadOnlyList<Profile> BuiltIns()
    {
        var classic = new Profile { Id = "classic", Name = "Classic" };
        var night = new Profile
        {
            Id = "night", Name = "Night", Brightness = 90,
            Groups = new()
            {
                [KeyGroup.Letters] = new(0xFF, 0x80, 0x00),
                [KeyGroup.Numbers] = new(0xFF, 0x40, 0x00),
                [KeyGroup.Symbols] = new(0xFF, 0x40, 0x00),
                [KeyGroup.Function] = new(0x80, 0x00, 0x00),
                [KeyGroup.Modifiers] = new(0x80, 0x00, 0x00),
                [KeyGroup.Navigation] = new(0x80, 0x00, 0x00),
                [KeyGroup.Special] = new(0xFF, 0x00, 0x00),
                [KeyGroup.Space] = new(0xFF, 0x80, 0x00),
            },
        };
        // Yellow would hardly differ from amber letters; a brighter yellow keeps the UA flash visible.
        night.Language.Colors[Lang.Ua] = new(0xFF, 0xFF, 0x00);
        var contrast = new Profile
        {
            Id = "contrast", Name = "Contrast",
            Groups = new()
            {
                [KeyGroup.Letters] = new(0x00, 0xFF, 0xFF),
                [KeyGroup.Numbers] = new(0xFF, 0x00, 0xFF),
                [KeyGroup.Symbols] = new(0xFF, 0x00, 0xFF),
                [KeyGroup.Function] = new(0x00, 0x00, 0xFF),
                [KeyGroup.Modifiers] = new(0x00, 0x00, 0xFF),
                [KeyGroup.Navigation] = new(0xFF, 0x80, 0x00),
                [KeyGroup.Special] = new(0xFF, 0x80, 0x00),
                [KeyGroup.Space] = new(0x00, 0xFF, 0xFF),
            },
        };
        foreach (Profile p in new[] { classic, night, contrast }) p.Preset = CurrentPreset;
        return [classic, night, contrast];
    }

    /// <summary>The factory version of a built-in profile, or null for a user profile.</summary>
    public static Profile? BuiltIn(string id) => BuiltIns().FirstOrDefault(p => p.Id == id);
}

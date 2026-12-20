// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
namespace K8Lighting.Core;

/// <summary>How a language switch is shown.</summary>
public enum LanguageEffect
{
    /// <summary>The language's letters flash once in the language colour.</summary>
    Flash,

    /// <summary>Two short flashes.</summary>
    DoubleFlash,

    /// <summary>A wave of the language colour runs from the indicator key over the letters.</summary>
    Wave,

    /// <summary>The colours change smoothly, without an accent colour.</summary>
    Fade,
}

/// <summary>How Caps Lock is shown while it is on.</summary>
public enum CapsIndication
{
    Off,

    /// <summary>The Caps Lock key takes the Caps colour.</summary>
    Key,

    /// <summary>Every letter key of the language takes the Caps colour.</summary>
    Letters,
}

/// <summary>How the keyboard shows the active input language and Caps Lock.</summary>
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

    public LanguageEffect Effect { get; set; } = LanguageEffect.Flash;

    public CapsIndication Caps { get; set; } = CapsIndication.Key;

    /// <summary>Cyan: one that none of the built-in Esc/Tab/Caps colours or language colours use.</summary>
    public Rgb CapsColor { get; set; } = new(0x00, 0xFF, 0xFF);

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
        Effect = Effect, Caps = Caps, CapsColor = CapsColor,
    };
}

/// <summary>Colours that replace the common ones of a profile for one language. Both parts are partial.</summary>
public sealed class ColorSet
{
    public Dictionary<KeyGroup, Rgb> Groups { get; set; } = [];
    public Dictionary<string, Rgb> Keys { get; set; } = new(StringComparer.Ordinal);

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEmpty => Groups.Count == 0 && Keys.Count == 0;

    public ColorSet Clone() => new() { Groups = new(Groups), Keys = new(Keys, StringComparer.Ordinal) };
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

    /// <summary>Colours for one language that differ from the common ones.</summary>
    public Dictionary<Lang, ColorSet> PerLanguage { get; set; } = [];

    /// <summary>
    /// The colour of <paramref name="key"/> in <paramref name="lang"/>, before letter
    /// extension and the indicator. Precedence: the language's key colour, the common
    /// key colour, the language's group colour, the common group colour.
    /// </summary>
    public Rgb KeyColor(Key key, Lang? lang)
    {
        ArgumentNullException.ThrowIfNull(key);
        ColorSet? set = Set(lang);
        if (set is not null && set.Keys.TryGetValue(key.Id, out Rgb own)) return own;
        if (Keys.TryGetValue(key.Id, out Rgb common)) return common;
        return GroupColor(key.Group, lang);
    }

    /// <summary>The group colour in <paramref name="lang"/> (null: the common colour).</summary>
    public Rgb GroupColor(KeyGroup group, Lang? lang) =>
        Set(lang) is ColorSet set && set.Groups.TryGetValue(group, out Rgb c) ? c : Groups.GetValueOrDefault(group);

    public bool HasGroupOverride(KeyGroup group, Lang lang) => Set(lang)?.Groups.ContainsKey(group) == true;

    public bool HasOverrides(Lang lang) => Set(lang) is { IsEmpty: false };

    private ColorSet? Set(Lang? lang) => lang is Lang l && PerLanguage.TryGetValue(l, out ColorSet? set) ? set : null;

    private ColorSet Edit(Lang lang)
    {
        if (!PerLanguage.TryGetValue(lang, out ColorSet? set)) PerLanguage[lang] = set = new();
        return set;
    }

    /// <summary>Sets a group colour for every language (null) or only for one.</summary>
    public void SetGroup(KeyGroup group, Rgb color, Lang? lang)
    {
        if (lang is Lang l) Edit(l).Groups[group] = color;
        else Groups[group] = color;
    }

    public void SetKey(string id, Rgb color, Lang? lang)
    {
        if (lang is Lang l) Edit(l).Keys[id] = color;
        else Keys[id] = color;
    }

    /// <summary>Common scope: back to the group colour. Language scope: back to the common colour.</summary>
    public void ClearKey(string id, Lang? lang)
    {
        if (lang is Lang l) Set(l)?.Keys.Remove(id);
        else Keys.Remove(id);
        Prune();
    }

    public void ClearGroup(KeyGroup group, Lang lang)
    {
        Set(lang)?.Groups.Remove(group);
        Prune();
    }

    public void ClearLanguage(Lang lang) => PerLanguage.Remove(lang);

    private void Prune()
    {
        foreach (Lang l in PerLanguage.Where(p => p.Value.IsEmpty).Select(p => p.Key).ToList()) PerLanguage.Remove(l);
    }

    /// <summary>Every colour stored in the profile, for checks.</summary>
    public IEnumerable<Rgb> AllColors() =>
        Groups.Values.Concat(Keys.Values).Concat(Language.Colors.Values).Append(Language.CapsColor)
            .Concat(PerLanguage.Values.SelectMany(s => s.Groups.Values.Concat(s.Keys.Values)));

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
        PerLanguage = PerLanguage.ToDictionary(p => p.Key, p => p.Value.Clone()),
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
        PerLanguage = factory.PerLanguage.ToDictionary(p => p.Key, p => p.Value.Clone());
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
        PerLanguage = (PerLanguage ?? []).Where(p => Enum.IsDefined(p.Key) && p.Value is not null)
            .ToDictionary(p => p.Key, p => new ColorSet
            {
                Groups = (p.Value.Groups ?? []).Where(g => Enum.IsDefined(g.Key)).ToDictionary(g => g.Key, g => g.Value),
                Keys = (p.Value.Keys ?? []).Where(k => KeyMap.TryGet(k.Key, out _))
                    .ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal),
            });
        Prune();
        Language ??= new();
        Language.Colors ??= [];
        foreach (var (lang, color) in new LanguageStyle().Colors) Language.Colors.TryAdd(lang, color);
        if (!KeyMap.TryGet(Language.IndicatorKey ?? "", out _)) Language.IndicatorKey = "Escape";
        if (!Enum.IsDefined(Language.Effect)) Language.Effect = LanguageEffect.Flash;
        if (!Enum.IsDefined(Language.Caps)) Language.Caps = CapsIndication.Key;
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

    /// <summary>
    /// A start for game profiles: dark keys, WASD and the keys around it lit, the
    /// language indicator on Esc kept, no letter effect while playing.
    /// </summary>
    public static Profile GameTemplate(string name)
    {
        var red = new Rgb(0xFF, 0x00, 0x00);
        var orange = new Rgb(0xFF, 0x80, 0x00);
        var yellow = new Rgb(0xFF, 0xFF, 0x00);
        var dim = new Rgb(0x00, 0x00, 0x80);
        var p = new Profile { Name = name, Brightness = 200 };
        foreach (KeyGroup g in p.Groups.Keys.ToList()) p.Groups[g] = dim;
        p.Groups[KeyGroup.Space] = orange;
        foreach (string id in new[] { "KeyW", "KeyA", "KeyS", "KeyD" }) p.Keys[id] = red;
        foreach (string id in new[] { "KeyQ", "KeyE", "KeyR", "KeyF", "KeyC", "KeyG", "Tab", "ShiftLeft", "ControlLeft" }) p.Keys[id] = orange;
        foreach (string id in new[] { "Digit1", "Digit2", "Digit3", "Digit4", "Digit5" }) p.Keys[id] = yellow;
        p.Language.ExtendLetters = false;
        p.Language.FlashEnabled = false;
        p.Language.Caps = CapsIndication.Key;
        return p;
    }

    /// <summary>The factory version of a built-in profile, or null for a user profile.</summary>
    public static Profile? BuiltIn(string id) => BuiltIns().FirstOrDefault(p => p.Id == id);
}

// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
namespace K8Lighting.Core;

/// <summary>How calmly a colour shows on the K8.</summary>
public enum ColorRating
{
    /// <summary>One LED channel (or off): only the scan rate itself.</summary>
    Good,

    /// <summary>Two channels lit in different scan slots: usually fine.</summary>
    Fair,

    /// <summary>All three channels, or a faint tint: visibly composite, may flicker.</summary>
    Poor,
}

/// <summary>
/// Colour advice for the K8 LED driver. The SN32F24xB driver lights one colour
/// channel of one key row per scan slot (6 rows × 3 channels), so the red, green
/// and blue parts of a key are lit at different moments. The more channels a colour
/// needs, and the shorter (fainter) a channel's pulse, the more it flickers and
/// breaks apart when the eyes move.
/// </summary>
public static class ColorQuality
{
    /// <summary>A channel is a faint tint when it is lit but below 1/8 of the strongest one.</summary>
    public static bool IsFaint(byte channel, byte strongest) => channel > 0 && channel * 8 < strongest;

    public static int Channels(Rgb c) => (c.R > 0 ? 1 : 0) + (c.G > 0 ? 1 : 0) + (c.B > 0 ? 1 : 0);

    public static bool HasFaintTint(Rgb c)
    {
        byte max = Math.Max(c.R, Math.Max(c.G, c.B));
        return IsFaint(c.R, max) || IsFaint(c.G, max) || IsFaint(c.B, max);
    }

    public static ColorRating Rate(Rgb c) =>
        HasFaintTint(c) || Channels(c) == 3 ? ColorRating.Poor : Channels(c) == 2 ? ColorRating.Fair : ColorRating.Good;

    /// <summary>Removes faint tints, e.g. #E01010 becomes #E00000. Other channels are kept.</summary>
    public static Rgb Clean(Rgb c)
    {
        byte max = Math.Max(c.R, Math.Max(c.G, c.B));
        return new(IsFaint(c.R, max) ? (byte)0 : c.R, IsFaint(c.G, max) ? (byte)0 : c.G, IsFaint(c.B, max) ? (byte)0 : c.B);
    }

    /// <summary>Smallest per-channel difference at which a flash between two colours is clearly seen.</summary>
    public const int FlashContrast = 96;

    public static bool Distinct(Rgb a, Rgb b) =>
        Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B))) >= FlashContrast;

    /// <summary>Recommended colours: one or two channels at full strength.</summary>
    public static IReadOnlyList<Rgb> Palette { get; } =
    [
        new(0xFF, 0x00, 0x00), new(0xFF, 0x40, 0x00), new(0xFF, 0x80, 0x00), new(0xFF, 0xC0, 0x00),
        new(0xFF, 0xFF, 0x00), new(0x80, 0xFF, 0x00), new(0x00, 0xFF, 0x00), new(0x00, 0xFF, 0x80),
        new(0x00, 0xFF, 0xFF), new(0x00, 0x80, 0xFF), new(0x00, 0x00, 0xFF), new(0x80, 0x00, 0xFF),
        new(0xFF, 0x00, 0xFF), new(0xFF, 0x00, 0x80),
    ];

    /// <summary>Distinct colours a profile uses that rate <see cref="ColorRating.Poor"/>.</summary>
    public static IReadOnlyList<Rgb> PoorColors(Profile profile) =>
        profile.AllColors().Where(c => Rate(c) == ColorRating.Poor).Distinct().ToList();

    /// <summary>
    /// Languages a switch to which would hardly be seen. A switch shows when the
    /// effect's accent colour stands out on the language's letters, or when the
    /// letters themselves change colour coming from the other language. The smooth
    /// change has no accent, so only the letter colours count for it.
    /// </summary>
    public static IReadOnlyList<Lang> HiddenFlashes(Profile profile)
    {
        var hidden = new List<Lang>();
        foreach (Lang lang in Languages.All)
        {
            Rgb letters = profile.GroupColor(KeyGroup.Letters, lang);
            bool accent = profile.Language.Effect != LanguageEffect.Fade &&
                Distinct(profile.Language.Colors.GetValueOrDefault(lang), letters);
            if (accent) continue;
            if (Languages.All.Any(other => other != lang && !Distinct(letters, profile.GroupColor(KeyGroup.Letters, other))))
                hidden.Add(lang);
        }
        return hidden;
    }

    /// <summary>True when the Caps Lock colour can hardly be told from what it replaces.</summary>
    public static bool HiddenCaps(Profile profile) => profile.Language.Caps switch
    {
        CapsIndication.Key => !Distinct(profile.Language.CapsColor, profile.KeyColor(KeyMap.Get("CapsLock"), null)),
        CapsIndication.Letters => !Distinct(profile.Language.CapsColor, profile.GroupColor(KeyGroup.Letters, null)),
        _ => false,
    };

    /// <summary>Cleans faint tints in every colour of the profile; returns how many colours changed.</summary>
    public static int CleanProfile(Profile profile)
    {
        int changed = 0;
        Rgb Fix(Rgb c)
        {
            Rgb clean = Clean(c);
            if (clean != c) changed++;
            return clean;
        }
        foreach (KeyGroup g in profile.Groups.Keys.ToList()) profile.Groups[g] = Fix(profile.Groups[g]);
        foreach (string k in profile.Keys.Keys.ToList()) profile.Keys[k] = Fix(profile.Keys[k]);
        foreach (Lang l in profile.Language.Colors.Keys.ToList()) profile.Language.Colors[l] = Fix(profile.Language.Colors[l]);
        profile.Language.CapsColor = Fix(profile.Language.CapsColor);
        foreach (ColorSet set in profile.PerLanguage.Values)
        {
            foreach (KeyGroup g in set.Groups.Keys.ToList()) set.Groups[g] = Fix(set.Groups[g]);
            foreach (string k in set.Keys.Keys.ToList()) set.Keys[k] = Fix(set.Keys[k]);
        }
        return changed;
    }
}

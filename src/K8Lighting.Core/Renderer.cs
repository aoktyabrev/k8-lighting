// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
namespace K8Lighting.Core;

/// <summary>Computes the 87 key colours for a profile and the active language.</summary>
public static class Renderer
{
    /// <summary>The steady colour of every key.</summary>
    public static Rgb[] Frame(Profile profile, LetterLayout letters)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(letters);
        var frame = new Rgb[KeyMap.Count];
        Lang lang = letters.Lang;
        Rgb letterColor = profile.GroupColor(KeyGroup.Letters, lang);
        foreach (Key key in KeyMap.Keys)
        {
            Rgb color = profile.KeyColor(key, lang);
            // A key that is a letter only in this language takes the Letters
            // colour; this is what makes RU/UA show more letter keys than EN.
            // A key colour set for this very language wins over the extension.
            if (profile.Language.ExtendLetters && key.Group != KeyGroup.Letters && letters.IsLetter(key.Id) &&
                profile.PerLanguage.GetValueOrDefault(lang)?.Keys.ContainsKey(key.Id) != true)
                color = letterColor;
            frame[key.Led] = color;
        }
        if (profile.Language.IndicatorEnabled && KeyMap.TryGet(profile.Language.IndicatorKey, out Key indicator))
            frame[indicator.Led] = profile.Language.Colors.GetValueOrDefault(letters.Lang);
        return frame;
    }

    /// <summary>LEDs of the keys that type a letter in this language.</summary>
    public static bool[] LetterMask(LetterLayout letters)
    {
        var mask = new bool[KeyMap.Count];
        foreach (Key key in KeyMap.Keys) mask[key.Led] = letters.IsLetter(key.Id);
        return mask;
    }
}

/// <summary>One flash of a set of keys towards a colour and back.</summary>
public sealed record Flash(bool[] Mask, Rgb Color, int DurationMs)
{
    /// <summary>
    /// Flash strength 0..1 at <paramref name="elapsedMs"/>: a fast rise (15%),
    /// a short hold (20%) and an eased fall (65%); 0 outside the flash.
    /// </summary>
    public double Strength(double elapsedMs)
    {
        if (elapsedMs < 0 || elapsedMs >= DurationMs) return 0;
        double t = elapsedMs / DurationMs;
        if (t < 0.15) return t / 0.15;
        if (t < 0.35) return 1;
        double fall = (t - 0.35) / 0.65;
        return 1 - fall * fall * (3 - 2 * fall);
    }

    public Rgb[] Apply(Rgb[] steady, double elapsedMs)
    {
        double k = Strength(elapsedMs);
        var frame = (Rgb[])steady.Clone();
        if (k <= 0) return frame;
        for (int i = 0; i < frame.Length; ++i)
            if (Mask[i]) frame[i] = Rgb.Lerp(steady[i], Color, k);
        return frame;
    }
}

/// <summary>What the keyboard should show: a steady frame and an optional flash.</summary>
public sealed record Scene(Rgb[] Steady, byte Brightness, Flash? Flash = null, long FlashStartTicks = 0)
{
    public bool Animating(long nowTicks) =>
        Flash is not null && ElapsedMs(nowTicks) < Flash.DurationMs;

    public Rgb[] Render(long nowTicks) => Flash is null ? Steady : Flash.Apply(Steady, ElapsedMs(nowTicks));

    private double ElapsedMs(long nowTicks) =>
        (nowTicks - FlashStartTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
}

// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
namespace K8Lighting.Core;

/// <summary>Computes the 87 key colours for a profile and the active language.</summary>
public static class Renderer
{
    /// <summary>The steady colour of every key.</summary>
    public static Rgb[] Frame(Profile profile, LetterLayout letters, bool capsLock = false)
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
        if (capsLock && profile.Language.Caps == CapsIndication.Letters)
            foreach (Key key in KeyMap.Keys.Where(k => letters.IsLetter(k.Id))) frame[key.Led] = profile.Language.CapsColor;
        if (capsLock && profile.Language.Caps == CapsIndication.Key)
            frame[KeyMap.Get("CapsLock").Led] = profile.Language.CapsColor;
        if (profile.Language.IndicatorEnabled && KeyMap.TryGet(profile.Language.IndicatorKey, out Key indicator))
            frame[indicator.Led] = profile.Language.Colors.GetValueOrDefault(letters.Lang);
        return frame;
    }

    /// <summary>The effect of a switch to the language of <paramref name="letters"/>, or null when it is off.</summary>
    public static Effect? SwitchEffect(Profile profile, LetterLayout letters)
    {
        LanguageStyle style = profile.Language;
        if (!style.FlashEnabled) return null;
        bool[] mask = LetterMask(letters);
        Rgb color = style.Colors.GetValueOrDefault(letters.Lang);
        return style.Effect switch
        {
            LanguageEffect.DoubleFlash => new Flash(mask, color, style.FlashMs, Pulses: 2),
            LanguageEffect.Wave => new Wave(mask, color, style.FlashMs, style.IndicatorKey),
            LanguageEffect.Fade => new Fade(style.FlashMs),
            _ => new Flash(mask, color, style.FlashMs),
        };
    }

    /// <summary>LEDs of the keys that type a letter in this language.</summary>
    public static bool[] LetterMask(LetterLayout letters)
    {
        var mask = new bool[KeyMap.Count];
        foreach (Key key in KeyMap.Keys) mask[key.Led] = letters.IsLetter(key.Id);
        return mask;
    }
}

/// <summary>An animated change from one frame to another, e.g. on a language switch.</summary>
public abstract record Effect(int DurationMs)
{
    /// <summary>The frame at <paramref name="elapsedMs"/>; <paramref name="after"/> once the effect is over.</summary>
    public abstract Rgb[] Apply(Rgb[] before, Rgb[] after, double elapsedMs);

    protected double Progress(double elapsedMs) => DurationMs <= 0 ? 1 : Math.Clamp(elapsedMs / DurationMs, 0, 1);

    protected static double Smooth(double t) => t * t * (3 - 2 * t);

    protected static Rgb[] Blend(Rgb[] before, Rgb[] after, double t)
    {
        var frame = new Rgb[after.Length];
        for (int i = 0; i < frame.Length; ++i) frame[i] = Rgb.Lerp(i < before.Length ? before[i] : after[i], after[i], t);
        return frame;
    }
}

/// <summary>
/// The masked keys flash towards a colour once (or <paramref name="Pulses"/> times)
/// while the whole keyboard crosses over from the old frame to the new one.
/// </summary>
public sealed record Flash(bool[] Mask, Rgb Color, int DurationMs, int Pulses = 1) : Effect(DurationMs)
{
    /// <summary>
    /// Flash strength 0..1 at <paramref name="elapsedMs"/>: per pulse a fast rise (15%),
    /// a short hold (20%) and an eased fall (65%); 0 outside the flash.
    /// </summary>
    public double Strength(double elapsedMs)
    {
        if (elapsedMs < 0 || elapsedMs >= DurationMs) return 0;
        int pulses = Math.Max(1, Pulses);
        double t = elapsedMs / DurationMs * pulses;
        t -= Math.Floor(t);
        if (t < 0.15) return t / 0.15;
        if (t < 0.35) return 1;
        double fall = (t - 0.35) / 0.65;
        return 1 - fall * fall * (3 - 2 * fall);
    }

    public Rgb[] Apply(Rgb[] steady, double elapsedMs) => Apply(steady, steady, elapsedMs);

    public override Rgb[] Apply(Rgb[] before, Rgb[] after, double elapsedMs)
    {
        if (elapsedMs >= DurationMs) return (Rgb[])after.Clone();
        // The base changes while the first rise covers it.
        Rgb[] frame = Blend(before, after, Smooth(Math.Clamp(elapsedMs / (DurationMs * 0.35 / Math.Max(1, Pulses)), 0, 1)));
        double k = Strength(elapsedMs);
        if (k <= 0) return frame;
        for (int i = 0; i < frame.Length; ++i)
            if (Mask[i]) frame[i] = Rgb.Lerp(frame[i], Color, k);
        return frame;
    }
}

/// <summary>A wave of the colour runs from an origin key across the keyboard and leaves the new frame behind it.</summary>
public sealed record Wave(bool[] Mask, Rgb Color, int DurationMs, string OriginKey) : Effect(DurationMs)
{
    private const double Width = 0.22;

    /// <summary>Distance of every LED from the origin, 0..1.</summary>
    public static double[] Distances(string originKey)
    {
        Key origin = KeyMap.TryGet(originKey, out Key k) ? k : KeyMap.Get("Escape");
        var d = new double[KeyMap.Count];
        foreach (Key key in KeyMap.Keys)
        {
            double dx = key.X + key.Width / 2 - (origin.X + origin.Width / 2);
            double dy = (key.Y + key.Height / 2 - (origin.Y + origin.Height / 2)) * 1.6;
            d[key.Led] = Math.Sqrt(dx * dx + dy * dy);
        }
        double max = d.Max();
        for (int i = 0; i < d.Length; ++i) d[i] = max > 0 ? d[i] / max : 0;
        return d;
    }

    public override Rgb[] Apply(Rgb[] before, Rgb[] after, double elapsedMs)
    {
        if (elapsedMs >= DurationMs) return (Rgb[])after.Clone();
        double[] distance = Distances(OriginKey);
        // The front travels before -Width after 1 + Width so every key sees the whole crest.
        double front = -Width + Progress(elapsedMs) * (1 + 2 * Width);
        var frame = new Rgb[after.Length];
        for (int i = 0; i < frame.Length; ++i)
        {
            double behind = Math.Clamp((front - distance[i]) / Width + 0.5, 0, 1);
            Rgb base_ = Rgb.Lerp(i < before.Length ? before[i] : after[i], after[i], Smooth(behind));
            double crest = Math.Max(0, 1 - Math.Abs(front - distance[i]) / Width);
            frame[i] = Mask[i] && crest > 0 ? Rgb.Lerp(base_, Color, Smooth(crest)) : base_;
        }
        return frame;
    }
}

/// <summary>A smooth cross-fade from the old frame to the new one.</summary>
public sealed record Fade(int DurationMs) : Effect(DurationMs)
{
    public override Rgb[] Apply(Rgb[] before, Rgb[] after, double elapsedMs) =>
        elapsedMs >= DurationMs ? (Rgb[])after.Clone() : Blend(before, after, Smooth(Progress(elapsedMs)));
}

/// <summary>What the keyboard should show: a steady frame, reached through an optional effect from <paramref name="From"/>.</summary>
public sealed record Scene(Rgb[] Steady, byte Brightness, Effect? Flash = null, long FlashStartTicks = 0, Rgb[]? From = null)
{
    public bool Animating(long nowTicks) =>
        Flash is not null && ElapsedMs(nowTicks) < Flash.DurationMs;

    public Rgb[] Render(long nowTicks) =>
        Flash is null || !Animating(nowTicks) ? Steady : Flash.Apply(From ?? Steady, Steady, ElapsedMs(nowTicks));

    private double ElapsedMs(long nowTicks) =>
        (nowTicks - FlashStartTicks) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
}

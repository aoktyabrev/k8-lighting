// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
namespace K8Lighting.Core;

/// <summary>Modifier keys held together.</summary>
[Flags]
public enum Mods
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
    Win = 8,
}

public static class ModsText
{
    private static readonly (Mods Flag, string Name)[] Order =
        [(Mods.Ctrl, "Ctrl"), (Mods.Alt, "Alt"), (Mods.Shift, "Shift"), (Mods.Win, "Win")];

    /// <summary>Canonical text such as "Ctrl+Shift".</summary>
    public static string Format(Mods mods) =>
        mods == Mods.None ? "" : string.Join("+", Order.Where(o => mods.HasFlag(o.Flag)).Select(o => o.Name));

    public static bool TryParse(string? text, out Mods mods)
    {
        mods = Mods.None;
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (string part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var match = Order.FirstOrDefault(o => string.Equals(o.Name, part, StringComparison.OrdinalIgnoreCase));
            if (match.Name is null) return false;
            mods |= match.Flag;
        }
        return mods != Mods.None;
    }

    /// <summary>The keys that are the held modifiers themselves.</summary>
    public static IEnumerable<string> KeysOf(Mods mods)
    {
        if (mods.HasFlag(Mods.Ctrl)) { yield return "ControlLeft"; yield return "ControlRight"; }
        if (mods.HasFlag(Mods.Alt)) { yield return "AltLeft"; yield return "AltRight"; }
        if (mods.HasFlag(Mods.Shift)) { yield return "ShiftLeft"; yield return "ShiftRight"; }
        if (mods.HasFlag(Mods.Win)) { yield return "MetaLeft"; yield return "MetaRight"; }
    }
}

public enum HintStyle
{
    /// <summary>Hint keys take the hint colour.</summary>
    Color,

    /// <summary>Hint keys blink in the hint colour.</summary>
    Blink,
}

public enum HintOthers
{
    /// <summary>Other keys keep their colours.</summary>
    Keep,

    /// <summary>Other keys are dimmed.</summary>
    Dim,

    /// <summary>Other keys are off.</summary>
    Off,
}

/// <summary>Keys worth showing for each modifier combination, in some programs or everywhere.</summary>
public sealed class HintSet
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Set";

    /// <summary>Unchecked sets are kept but not used.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Program file names; empty means every program (a default set).</summary>
    public List<string> Programs { get; set; } = [];

    /// <summary>When its program is in front, use only this set, not the default sets.</summary>
    public bool ReplaceDefault { get; set; }

    /// <summary>Combination ("Ctrl+Shift") → key ids.</summary>
    public Dictionary<string, List<string>> Combos { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> KeysFor(Mods mods) =>
        Combos.TryGetValue(ModsText.Format(mods), out List<string>? keys) ? keys : [];

    public void Toggle(Mods mods, string key)
    {
        string combo = ModsText.Format(mods);
        if (!Combos.TryGetValue(combo, out List<string>? keys)) Combos[combo] = keys = [];
        if (!keys.Remove(key)) keys.Add(key);
        if (keys.Count == 0) Combos.Remove(combo);
    }

    public HintSet Clone(bool newId = false) => new()
    {
        Id = newId ? Guid.NewGuid().ToString("N") : Id, Name = Name, Enabled = Enabled, Programs = [.. Programs], ReplaceDefault = ReplaceDefault,
        Combos = Combos.ToDictionary(p => p.Key, p => new List<string>(p.Value), StringComparer.OrdinalIgnoreCase),
    };

    public void Normalize()
    {
        if (string.IsNullOrWhiteSpace(Id) || Id.Length > 64) Id = Guid.NewGuid().ToString("N");
        Name = string.IsNullOrWhiteSpace(Name) ? "Set" : Name.Trim();
        if (Name.Length > 60) Name = Name[..60];
        Programs = (Programs ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => ProfileStore.FileName(p.Trim()))
            .Where(p => p.Length is > 0 and <= 260).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var combos = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (text, keys) in Combos ?? [])
        {
            if (!ModsText.TryParse(text, out Mods mods) || keys is null) continue;
            List<string> valid = keys.Where(k => k is not null && KeyMap.TryGet(k, out _)).Distinct(StringComparer.Ordinal).ToList();
            if (valid.Count > 0) combos[ModsText.Format(mods)] = valid;
        }
        Combos = combos;
    }
}

/// <summary>How shortcut hints look and which sets exist.</summary>
public sealed class HintOptions
{
    public bool Enabled { get; set; } = true;

    /// <summary>How long a modifier must be held before hints appear; quick shortcuts finish before.</summary>
    public int DelayMs { get; set; } = 300;

    public HintStyle Style { get; set; } = HintStyle.Color;
    public Rgb Color { get; set; } = new(0xFF, 0xFF, 0x00);

    /// <summary>The held modifier keys themselves.</summary>
    public Rgb ModifierColor { get; set; } = new(0xFF, 0x80, 0x00);

    public HintOthers Others { get; set; } = HintOthers.Off;
    public int DimPercent { get; set; } = 20;
    public int BlinkMs { get; set; } = 500;

    /// <summary>Show hints for Shift alone. Off by default: typing capitals would light them all the time.</summary>
    public bool ShiftAlone { get; set; }

    public List<HintSet> Sets { get; set; } = BuiltInSets();

    public const int MinDelayMs = 0, MaxDelayMs = 2000, MinBlinkMs = 200, MaxBlinkMs = 2000;

    public void Normalize()
    {
        DelayMs = Math.Clamp(DelayMs, MinDelayMs, MaxDelayMs);
        BlinkMs = Math.Clamp(BlinkMs, MinBlinkMs, MaxBlinkMs);
        DimPercent = Math.Clamp(DimPercent, 5, 80);
        if (!Enum.IsDefined(Style)) Style = HintStyle.Color;
        if (!Enum.IsDefined(Others)) Others = HintOthers.Off;
        Sets = (Sets ?? []).Where(s => s is not null).ToList();
        foreach (HintSet set in Sets) set.Normalize();
        Sets = Sets.GroupBy(s => s.Id).Select(g => g.First()).ToList();
    }

    /// <summary>The sets that apply while <paramref name="program"/> is in front.</summary>
    public IReadOnlyList<HintSet> SetsFor(string? program)
    {
        List<HintSet> own = program is null ? [] :
            Sets.Where(s => s.Enabled && s.Programs.Contains(program, StringComparer.OrdinalIgnoreCase)).ToList();
        if (own.Any(s => s.ReplaceDefault)) return own;
        return [.. Sets.Where(s => s.Enabled && s.Programs.Count == 0), .. own];
    }

    /// <summary>Hint keys for <paramref name="mods"/> held in <paramref name="program"/>.</summary>
    public IReadOnlyCollection<string> KeysFor(string? program, Mods mods)
    {
        if (mods == Mods.None || (mods == Mods.Shift && !ShiftAlone)) return [];
        return SetsFor(program).SelectMany(s => s.KeysFor(mods)).ToHashSet(StringComparer.Ordinal);
    }

    public static HintSet? BuiltIn(string id) => BuiltInSets().FirstOrDefault(s => s.Id == id);

    /// <summary>Combinations offered in the editor; the first five are the everyday ones.</summary>
    public static IReadOnlyList<Mods> Combinations { get; } =
    [
        Mods.Ctrl, Mods.Alt, Mods.Win, Mods.Ctrl | Mods.Shift, Mods.Ctrl | Mods.Alt,
        Mods.Alt | Mods.Shift, Mods.Shift | Mods.Win, Mods.Ctrl | Mods.Win, Mods.Shift, Mods.Ctrl | Mods.Alt | Mods.Shift,
    ];

    public const int EverydayCombinations = 5;

    public static List<HintSet> BuiltInSets() => [Windows(), PhpStorm()];

    private static HintSet Make(string id, string name, string[] programs, params (string Combo, string Keys)[] combos)
    {
        var set = new HintSet { Id = id, Name = name, Programs = [.. programs] };
        foreach (var (combo, keys) in combos)
            set.Combos[combo] = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        set.Normalize();
        return set;
    }

    /// <summary>Common Windows shortcuts; applies in every program.</summary>
    private static HintSet Windows() => Make("windows", "Windows", [],
        ("Ctrl", "KeyC KeyV KeyX KeyZ KeyY KeyA KeyS KeyF KeyP KeyN KeyO KeyW KeyT KeyR Tab ArrowLeft ArrowRight Backspace Delete Home End"),
        ("Ctrl+Shift", "Escape KeyT KeyN Tab ArrowLeft ArrowRight"),
        ("Alt", "Tab F4 Enter Space ArrowLeft ArrowRight PrintScreen"),
        ("Win", "KeyD KeyE KeyL KeyR KeyI KeyS KeyV KeyX KeyA KeyN KeyG KeyK Tab Space Period ArrowLeft ArrowRight ArrowUp ArrowDown Digit1 Digit2 Digit3 Digit4 Digit5 PrintScreen"),
        ("Shift+Win", "KeyS ArrowLeft ArrowRight"),
        ("Ctrl+Alt", "Delete"));

    /// <summary>PhpStorm, default Windows keymap; added to the Windows set.</summary>
    private static HintSet PhpStorm() => Make("phpstorm", "PhpStorm", ["phpstorm64.exe", "phpstorm.exe"],
        ("Ctrl", "Space KeyD KeyY Slash KeyB KeyE KeyW KeyF KeyR KeyQ KeyP KeyG KeyN KeyH KeyJ KeyK KeyT Minus Equal F12"),
        ("Ctrl+Shift", "KeyN KeyF KeyR KeyA ArrowUp ArrowDown Slash Enter Space KeyU KeyJ F12 Backspace KeyE KeyV"),
        ("Alt", "Enter Insert Digit1 Digit9 F12 F7 ArrowUp ArrowDown ArrowLeft ArrowRight Home KeyJ"),
        ("Ctrl+Alt", "KeyL KeyO KeyS ArrowLeft ArrowRight KeyT KeyV KeyM KeyC KeyF KeyP KeyB KeyN KeyI KeyY"),
        ("Alt+Shift", "ArrowUp ArrowDown Insert F10 F9"),
        ("Shift", "F6 F10 F9 F11 Escape"),
        ("Ctrl+Alt+Shift", "KeyT KeyC KeyN"));
}

public static partial class HintRenderer
{
    /// <summary>
    /// The frame while hints show: hint keys in the hint colour, held modifiers in
    /// their colour, other keys kept, dimmed or off. <paramref name="keepLed"/> (the
    /// language indicator) keeps its colour.
    /// </summary>
    public static Rgb[] Apply(Rgb[] steady, HintOptions options, Mods held, IReadOnlyCollection<string> keys, int keepLed = -1)
    {
        var frame = new Rgb[steady.Length];
        for (int i = 0; i < frame.Length; ++i) frame[i] = Other(steady[i], options);
        if (keepLed >= 0 && keepLed < frame.Length) frame[keepLed] = steady[keepLed];
        foreach (string id in ModsText.KeysOf(held))
            if (KeyMap.TryGet(id, out Key k)) frame[k.Led] = options.ModifierColor;
        foreach (string id in keys)
            if (KeyMap.TryGet(id, out Key k)) frame[k.Led] = options.Color;
        return frame;
    }

    /// <summary>A key that is not a hint, as the options want it.</summary>
    public static Rgb Other(Rgb color, HintOptions options) => options.Others switch
    {
        HintOthers.Off => Rgb.Black,
        HintOthers.Dim => new((byte)(color.R * options.DimPercent / 100), (byte)(color.G * options.DimPercent / 100), (byte)(color.B * options.DimPercent / 100)),
        _ => color,
    };

    public static bool[] Mask(IReadOnlyCollection<string> keys)
    {
        var mask = new bool[KeyMap.Count];
        foreach (string id in keys)
            if (KeyMap.TryGet(id, out Key k)) mask[k.Led] = true;
        return mask;
    }
}

/// <summary>Masked keys switch between the frame and <paramref name="Off"/> every half period, for as long as it is shown.</summary>
public sealed record Blink(bool[] Mask, Rgb[] Off, int PeriodMs) : Effect(600_000)
{
    public override Rgb[] Apply(Rgb[] before, Rgb[] after, double elapsedMs)
    {
        var frame = (Rgb[])after.Clone();
        if (elapsedMs % PeriodMs < PeriodMs / 2.0) return frame;
        for (int i = 0; i < frame.Length; ++i)
            if (Mask[i]) frame[i] = Off[i];
        return frame;
    }
}

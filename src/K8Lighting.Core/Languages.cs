// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Collections.ObjectModel;
using System.Text;

namespace K8Lighting.Core;

public enum Lang { En, Ru, Ua }

public static class Languages
{
    public static IReadOnlyList<Lang> All { get; } = [Lang.En, Lang.Ru, Lang.Ua];

    public static string Code(Lang lang) => lang switch { Lang.En => "EN", Lang.Ru => "RU", _ => "UA" };

    /// <summary>Maps a Windows HKL to a supported language by its primary language id.</summary>
    public static Lang? FromHkl(long hkl) => (hkl & 0x3FF) switch
    {
        0x09 => Lang.En,
        0x19 => Lang.Ru,
        0x22 => Lang.Ua,
        _ => null,
    };
}

/// <summary>
/// Keys that type a letter in one layout, with the upper-case label to draw.
/// Built from the installed Windows layout when available, otherwise from the
/// standard layouts below.
/// </summary>
public sealed class LetterLayout
{
    public Lang Lang { get; }
    public ReadOnlyDictionary<string, string> Labels { get; }

    public LetterLayout(Lang lang, IDictionary<string, string> labels)
    {
        foreach (string id in labels.Keys)
            if (!KeyMap.TryGet(id, out _)) throw new ArgumentException($"Unknown key {id}.", nameof(labels));
        Lang = lang;
        Labels = new(new Dictionary<string, string>(labels, StringComparer.Ordinal));
    }

    public bool IsLetter(string keyId) => Labels.ContainsKey(keyId);

    public int Count => Labels.Count;

    /// <summary>True when <paramref name="text"/> is exactly one letter.</summary>
    public static bool IsLetterText(string text)
    {
        var runes = text.EnumerateRunes();
        if (!runes.MoveNext()) return false;
        Rune first = runes.Current;
        return !runes.MoveNext() && Rune.IsLetter(first);
    }

    // Standard Windows layouts: US, Russian (00000419), Ukrainian (00000422).
    private const string Rows = "KeyQ KeyW KeyE KeyR KeyT KeyY KeyU KeyI KeyO KeyP KeyA KeyS KeyD KeyF KeyG KeyH KeyJ KeyK KeyL KeyZ KeyX KeyC KeyV KeyB KeyN KeyM";

    public static LetterLayout Standard(Lang lang)
    {
        string[] ids = Rows.Split(' ');
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        if (lang == Lang.En)
        {
            foreach (string id in ids) labels[id] = id[3..];
            return new(lang, labels);
        }
        const string ru = "ЙЦУКЕНГШЩЗФЫВАПРОЛДЯЧСМИТЬ";
        for (int i = 0; i < ids.Length; ++i) labels[ids[i]] = ru[i].ToString();
        labels["BracketLeft"] = "Х";
        labels["Semicolon"] = "Ж";
        labels["Comma"] = "Б";
        labels["Period"] = "Ю";
        if (lang == Lang.Ru)
        {
            labels["Backquote"] = "Ё";
            labels["BracketRight"] = "Ъ";
            labels["Quote"] = "Э";
        }
        else
        {
            labels["KeyS"] = "І";
            labels["BracketRight"] = "Ї";
            labels["Quote"] = "Є";
        }
        return new(lang, labels);
    }
}

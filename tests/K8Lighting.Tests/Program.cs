// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Diagnostics;
using K8Lighting.Core;
using K8Lighting.Tests;

var tests = new (string Name, Action Body)[]
{
    ("key map has 87 keys in LED order", KeyMapTests.Layout),
    ("standard letters: EN 26, RU 33, UA 32", LetterTests.Counts),
    ("letter text detection", LetterTests.Text),
    ("frame: letters extend per language", RenderTests.Extend),
    ("frame: extension off keeps symbol colours", RenderTests.NoExtend),
    ("frame: per-key colour and indicator key", RenderTests.KeysAndIndicator),
    ("frame: colours per language", RenderTests.PerLanguage),
    ("frame: Caps Lock on the key or the letters", RenderTests.Caps),
    ("effects: flash, double flash, wave, fade", RenderTests.Effects),
    ("effects: scene reaches the new frame", RenderTests.SceneEnds),
    ("hints: sets per program, Shift alone, combos", HintTests.Sets),
    ("hints: frame with others kept, dimmed or off", HintTests.Frame),
    ("hints: blink and storage", HintTests.BlinkAndStore),
    ("settings: interface language", HintTests.UiLanguage),
    ("settings: app rules and game template", StoreTests.AppRules),
    ("profiles: per-language colours survive JSON and repair", StoreTests.PerLanguage),
    ("flash: rises, holds and returns", RenderTests.FlashCurve),
    ("flash: only letter keys change", RenderTests.FlashMask),
    ("colour parse and format", RenderTests.Colours),
    ("colour rating: channels and faint tints", ColorTests.Rating),
    ("colour clean-up removes faint tints only", ColorTests.Clean),
    ("built-in profiles: calm colours, visible flashes", ColorTests.BuiltIns),
    ("built-in profiles saved by 0.1 are upgraded", ColorTests.Upgrade),
    ("switch check: letters coloured per language", ColorTests.LettersPerLanguage),
    ("protocol: SET_LEDS chunks of 15", ProtocolTests.Chunks),
    ("protocol: rejects bad replies", ProtocolTests.Replies),
    ("session: handshake reads mode and colours", SessionTests.Handshake),
    ("session: sends only changed keys, volatile only", SessionTests.Diff),
    ("session: brightness change resends mode", SessionTests.Brightness),
    ("session: restore gives back colours and mode", SessionTests.Restore),
    ("session: wrong geometry is refused", SessionTests.Geometry),
    ("session: wrong protocol version is refused", SessionTests.Version),
    ("session: stale replies are skipped", SessionTests.Stale),
    ("session: silent keyboard times out", SessionTests.Silent),
    ("profiles: JSON round trip and repair", StoreTests.RoundTrip),
    ("profiles: corrupt files are skipped", StoreTests.Corrupt),
    ("engine: connects, shows and restores on exit", EngineTests.Lifecycle),
    ("engine: reconnects after unplug", EngineTests.Reconnect),
    ("engine: steps aside when the keyboard changes mode", EngineTests.TakeOver),
    ("engine: pause restores and resume retakes", EngineTests.PauseResume),
};

string? filter = args.Length > 0 ? args[0] : null;
int failed = 0, run = 0;
foreach (var (name, body) in tests)
{
    if (filter is not null && !name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
    ++run;
    try
    {
        body();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception e)
    {
        ++failed;
        Console.WriteLine($"FAIL {name}: {e.Message}");
    }
}
Console.WriteLine(failed == 0 ? $"All {run} tests passed." : $"{failed} of {run} tests failed.");
return failed == 0 ? 0 : 1;

namespace K8Lighting.Tests
{
    internal static class Assert
    {
        public static void True(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static void Equal<T>(T expected, T actual, string what)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new InvalidOperationException($"{what}: expected {expected}, got {actual}");
        }

        public static void Throws<T>(Action action, string what) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException($"{what}: expected {typeof(T).Name}");
        }

        public static void Eventually(Func<bool> condition, string what, int timeoutMs = 5000)
        {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < timeoutMs)
            {
                if (condition()) return;
                Thread.Sleep(10);
            }
            throw new InvalidOperationException($"Timed out: {what}");
        }
    }

    internal static class KeyMapTests
    {
        public static void Layout()
        {
            Assert.Equal(87, KeyMap.Keys.Count, "keys");
            Assert.True(KeyMap.Keys.Select((k, i) => k.Led == i).All(x => x), "LED order");
            Assert.Equal(KeyGroup.Special, KeyMap.Get("Escape").Group, "Esc group");
            Assert.Equal(KeyGroup.Space, KeyMap.Get("Space").Group, "Space group");
            Assert.Equal(26, KeyMap.Keys.Count(k => k.Group == KeyGroup.Letters), "letter keys");
        }
    }

    internal static class LetterTests
    {
        public static void Counts()
        {
            Assert.Equal(26, LetterLayout.Standard(Lang.En).Count, "EN");
            Assert.Equal(33, LetterLayout.Standard(Lang.Ru).Count, "RU");
            Assert.Equal(32, LetterLayout.Standard(Lang.Ua).Count, "UA");
            Assert.Equal("Ё", LetterLayout.Standard(Lang.Ru).Labels["Backquote"], "RU yo");
            Assert.Equal("Ї", LetterLayout.Standard(Lang.Ua).Labels["BracketRight"], "UA yi");
            Assert.True(!LetterLayout.Standard(Lang.Ua).IsLetter("Backquote"), "UA apostrophe is not a letter");
        }

        public static void Text()
        {
            Assert.True(LetterLayout.IsLetterText("ж"), "cyrillic");
            Assert.True(LetterLayout.IsLetterText("q"), "latin");
            Assert.True(!LetterLayout.IsLetterText("["), "bracket");
            Assert.True(!LetterLayout.IsLetterText("'"), "apostrophe");
            Assert.True(!LetterLayout.IsLetterText(""), "empty");
            Assert.True(!LetterLayout.IsLetterText("ab"), "two letters");
        }
    }

    internal static class ColorTests
    {
        public static void Rating()
        {
            Assert.Equal(ColorRating.Good, ColorQuality.Rate(new(0xFF, 0, 0)), "red");
            Assert.Equal(ColorRating.Good, ColorQuality.Rate(Rgb.Black), "off");
            Assert.Equal(ColorRating.Fair, ColorQuality.Rate(new(0xFF, 0x80, 0)), "orange");
            Assert.Equal(ColorRating.Poor, ColorQuality.Rate(new(0xFF, 0xFF, 0xFF)), "white");
            Assert.Equal(ColorRating.Poor, ColorQuality.Rate(new(0xE0, 0x10, 0x10)), "red with a faint tint");
            Assert.Equal(ColorRating.Poor, ColorQuality.Rate(new(0xFF, 0x10, 0x00)), "two channels, one faint");
            Assert.Equal(ColorRating.Fair, ColorQuality.Rate(new(0x80, 0x10, 0x00)), "dark orange is not a tint");
        }

        public static void Clean()
        {
            Assert.Equal(new Rgb(0xE0, 0, 0), ColorQuality.Clean(new(0xE0, 0x10, 0x10)), "tint removed");
            Assert.Equal(new Rgb(0xFF, 0xFF, 0xFF), ColorQuality.Clean(new(0xFF, 0xFF, 0xFF)), "white kept (no tint)");
            Assert.Equal(new Rgb(0xFF, 0x80, 0), ColorQuality.Clean(new(0xFF, 0x80, 0)), "orange kept");
            var p = new Profile();
            p.Groups[KeyGroup.Letters] = new(0x10, 0xF0, 0x08);
            p.Keys["KeyA"] = new(0xFF, 0x00, 0x00);
            Assert.Equal(1, ColorQuality.CleanProfile(p), "one colour changed");
            Assert.Equal(new Rgb(0, 0xF0, 0), p.Groups[KeyGroup.Letters], "group cleaned");
        }

        public static void Upgrade()
        {
            string folder = Directory.CreateTempSubdirectory("k8l-upgrade-").FullName;
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, "profiles"));
                File.WriteAllText(Path.Combine(folder, "profiles", "classic.json"), UpgradeData.OldClassic);
                var store = new ProfileStore(folder);
                var mine = new Profile { Name = "Mine" };
                mine.Groups[KeyGroup.Letters] = new(0xFF, 0xFF, 0xFF);
                store.SaveProfile(mine);
                List<Profile> loaded = store.LoadProfiles(_ => { });
                Profile classic = loaded.Single(p => p.Id == "classic");
                Profile user = loaded.Single(p => p.Id == mine.Id);
                Assert.Equal(0, classic.Preset, "old file has no preset");
                Assert.True(classic.UpgradeBuiltIn(), "old built-in upgraded");
                Assert.Equal(Profile.BuiltIn("classic")!.Groups[KeyGroup.Letters], classic.Groups[KeyGroup.Letters], "new letters");
                Assert.Equal(new Rgb(0xFF, 0, 0), classic.Language.Colors[Lang.Ru], "new RU colour");
                Assert.Equal(0, ColorQuality.PoorColors(classic).Count, "no composite colours after upgrade");
                Assert.True(!classic.UpgradeBuiltIn(), "second upgrade does nothing");
                Assert.True(!user.UpgradeBuiltIn(), "user profile untouched");
                Assert.Equal(new Rgb(0xFF, 0xFF, 0xFF), user.Groups[KeyGroup.Letters], "user colour kept");
                Assert.Equal(0, classic.Clone(newId: true).Preset, "a copy is a user profile");
                store.SaveProfile(classic);
                Profile again = store.LoadProfiles(_ => { }).Single(p => p.Id == "classic");
                Assert.Equal(Profile.CurrentPreset, again.Preset, "preset saved");
                Assert.True(!again.UpgradeBuiltIn(), "saved upgrade is final");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        public static void LettersPerLanguage()
        {
            var p = new Profile();
            p.Groups[KeyGroup.Letters] = new(0x00, 0xFF, 0x00);
            p.Language.Colors[Lang.En] = new(0x00, 0xFF, 0x00);
            p.Language.Colors[Lang.Ru] = new(0x00, 0xFF, 0xFF);
            p.Language.Colors[Lang.Ua] = new(0xFF, 0xFF, 0x00);
            p.SetGroup(KeyGroup.Letters, new(0x00, 0xFF, 0xFF), Lang.Ru);
            p.SetGroup(KeyGroup.Letters, new(0xFF, 0xFF, 0x00), Lang.Ua);
            foreach (LanguageEffect e in Enum.GetValues<LanguageEffect>())
            {
                p.Language.Effect = e;
                Assert.Equal(0, ColorQuality.HiddenFlashes(p).Count, $"{e}: letters in the language colour are a visible switch");
            }
            p.ClearLanguage(Lang.Ua);
            p.Language.Effect = LanguageEffect.Fade;
            Assert.True(ColorQuality.HiddenFlashes(p).SequenceEqual([Lang.En, Lang.Ua]), "fade: EN and UA letters alike");
            Assert.True(!System.Text.Json.JsonSerializer.Serialize(new ColorSet(), ProfileStore.Json).Contains("isEmpty", StringComparison.Ordinal), "IsEmpty not stored");
        }

        public static void BuiltIns()
        {
            foreach (Profile p in Profile.BuiltIns())
            {
                Assert.Equal(0, ColorQuality.PoorColors(p).Count, $"{p.Id}: no composite colours");
                Assert.Equal(0, ColorQuality.HiddenFlashes(p).Count, $"{p.Id}: every flash visible");
            }
            Assert.Equal(0, ColorQuality.PoorColors(new Profile()).Count, "new profile");
            Assert.True(ColorQuality.Palette.All(c => ColorQuality.Rate(c) != ColorRating.Poor), "palette");
            var white = new Profile();
            white.Groups[KeyGroup.Letters] = new(0x00, 0xF0, 0x10);
            Assert.True(ColorQuality.HiddenFlashes(white).Contains(Lang.En), "green flash on green letters is reported");
        }
    }

    internal static class HintTests
    {
        public static void Sets()
        {
            var o = new HintOptions();
            o.Normalize();
            IReadOnlyCollection<string> win = o.KeysFor("notepad.exe", Mods.Ctrl);
            Assert.True(win.Contains("KeyC") && win.Contains("KeyV") && !win.Contains("Slash"), "Windows Ctrl set everywhere");
            IReadOnlyCollection<string> php = o.KeysFor("PhpStorm64.exe", Mods.Ctrl);
            Assert.True(php.Contains("KeyC") && php.Contains("Slash") && php.Contains("Space"), "PhpStorm adds to Windows");
            Assert.True(o.KeysFor("phpstorm64.exe", Mods.Ctrl | Mods.Alt).Contains("KeyL"), "Ctrl+Alt+L reformat");
            Assert.Equal(0, o.KeysFor("phpstorm64.exe", Mods.Shift).Count, "Shift alone off by default");
            o.ShiftAlone = true;
            Assert.True(o.KeysFor("phpstorm64.exe", Mods.Shift).Contains("F6"), "Shift alone when enabled");
            Assert.Equal(0, o.KeysFor(null, Mods.None).Count, "nothing held");
            o.Sets[0].Enabled = false;
            Assert.True(!o.KeysFor("notepad.exe", Mods.Ctrl).Contains("KeyC"), "disabled set unused");
            o.Sets[0].Enabled = true;
            o.Sets.Single(s => s.Id == "phpstorm").ReplaceDefault = true;
            Assert.True(!o.KeysFor("phpstorm64.exe", Mods.Ctrl).Contains("KeyO") || o.Sets.Single(s => s.Id == "phpstorm").KeysFor(Mods.Ctrl).Contains("KeyO"), "replace: only PhpStorm keys");
            Assert.True(!o.KeysFor("phpstorm64.exe", Mods.Ctrl).Contains("KeyV"), "replace drops Windows Ctrl+V");
            Assert.Equal("Ctrl+Alt+Shift", ModsText.Format(Mods.Shift | Mods.Ctrl | Mods.Alt), "canonical order");
            Assert.True(ModsText.TryParse("shift+ctrl", out Mods m) && m == (Mods.Ctrl | Mods.Shift), "parse any order");
            var set = new HintSet();
            set.Toggle(Mods.Win, "KeyQ");
            Assert.True(set.KeysFor(Mods.Win).Contains("KeyQ"), "toggle on");
            set.Toggle(Mods.Win, "KeyQ");
            Assert.Equal(0, set.Combos.Count, "toggle off removes the empty combo");
        }

        public static void Frame()
        {
            var o = new HintOptions();
            var steady = Enumerable.Repeat(new Rgb(0, 0, 0xFF), 87).ToArray();
            string[] keys = ["KeyC", "KeyV"];
            int c = KeyMap.Get("KeyC").Led, q = KeyMap.Get("KeyQ").Led, ctrl = KeyMap.Get("ControlLeft").Led, esc = KeyMap.Get("Escape").Led;
            Rgb[] off = HintRenderer.Apply(steady, o, Mods.Ctrl, keys, esc);
            Assert.Equal(o.Color, off[c], "hint key");
            Assert.Equal(Rgb.Black, off[q], "others off");
            Assert.Equal(o.ModifierColor, off[ctrl], "held modifier");
            Assert.Equal(steady[esc], off[esc], "indicator kept");
            o.Others = HintOthers.Dim;
            Assert.Equal(new Rgb(0, 0, 0x33), HintRenderer.Apply(steady, o, Mods.Ctrl, keys)[q], "dimmed to 20%");
            o.Others = HintOthers.Keep;
            Assert.Equal(steady[q], HintRenderer.Apply(steady, o, Mods.Ctrl, keys)[q], "kept");
        }

        public static void UiLanguage()
        {
            string folder = Path.Combine(Path.GetTempPath(), "k8l-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var store = new ProfileStore(folder);
                Assert.True(!store.HasSettings && store.LoadSettings().UiLanguage is null, "first start: not chosen");
                AppSettings settings = store.LoadSettings();
                settings.UiLanguage = "ru";
                store.SaveSettings(settings);
                Assert.True(store.HasSettings && store.LoadSettings().UiLanguage == "ru", "kept");
                settings.UiLanguage = "xx";
                store.SaveSettings(settings);
                Assert.True(store.LoadSettings().UiLanguage is null, "unknown code dropped");
                Assert.Equal("en", AppSettings.UiLanguages[0].Code, "English first");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        public static void BlinkAndStore()
        {
            var on = Enumerable.Repeat(new Rgb(0xFF, 0xFF, 0), 87).ToArray();
            var off = new Rgb[87];
            var mask = HintRenderer.Mask(["KeyC"]);
            var blink = new Blink(mask, off, 400);
            int c = KeyMap.Get("KeyC").Led, v = KeyMap.Get("KeyV").Led;
            Assert.Equal(on[c], blink.Apply(on, on, 100)[c], "on half");
            Assert.Equal(Rgb.Black, blink.Apply(on, on, 300)[c], "off half");
            Assert.Equal(on[v], blink.Apply(on, on, 300)[v], "unmasked steady");

            string folder = Path.Combine(Path.GetTempPath(), "k8l-hints-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var store = new ProfileStore(folder);
                HintOptions fresh = store.LoadHints();
                Assert.Equal(2, fresh.Sets.Count, "built-in sets when no file");
                fresh.DelayMs = 99999;
                fresh.Sets[0].Toggle(Mods.Win, "KeyQ");
                fresh.Sets.Add(new HintSet { Name = "Mine", Programs = ["C:\\Tools\\x.exe", ""], Combos = new() { ["ctrl+nope"] = ["KeyA"], ["Alt"] = ["KeyA", "Nope"] } });
                store.SaveHints(fresh);
                HintOptions back = store.LoadHints();
                Assert.Equal(HintOptions.MaxDelayMs, back.DelayMs, "delay clamped");
                Assert.True(back.Sets[0].KeysFor(Mods.Win).Contains("KeyQ"), "edit kept");
                HintSet mine = back.Sets.Single(s => s.Name == "Mine");
                Assert.True(mine.Programs.SequenceEqual(["x.exe"]), "program file name only");
                Assert.True(mine.Combos.Count == 1 && mine.KeysFor(Mods.Alt).SequenceEqual(["KeyA"]), "bad combos and keys dropped");
                File.WriteAllText(Path.Combine(folder, "hints.json"), "{ broken");
                var warnings = new List<string>();
                Assert.Equal(2, store.LoadHints(warnings.Add).Sets.Count, "broken file: built-ins");
                Assert.Equal(1, warnings.Count, "broken file reported");
                Assert.True(!GameTemplates.All[1].Build("M").Hints && new Profile().Hints, "hints off in game profiles only");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }

    internal static class UpgradeData
    {
        // classic.json as version 0.1.0 saved it (no "preset"), with one user edit.
        public const string OldClassic = "{\"id\":\"classic\",\"name\":\"Classic\",\"brightness\":200," +
            "\"groups\":{\"Letters\":\"#FFFFFF\",\"Space\":\"#FFFFFF\"},\"keys\":{}," +
            "\"language\":{\"colors\":{\"En\":\"#00C850\",\"Ru\":\"#E00000\",\"Ua\":\"#FFB000\"}}}";
    }

    internal static class RenderTests
    {
        private static readonly Rgb Letter = new(255, 255, 255), Symbol = new(1, 2, 3);

        private static Profile Make()
        {
            var p = new Profile();
            p.Groups[KeyGroup.Letters] = Letter;
            p.Groups[KeyGroup.Symbols] = Symbol;
            return p;
        }

        private static Rgb At(Rgb[] frame, string id) => frame[KeyMap.Get(id).Led];

        public static void Extend()
        {
            Profile p = Make();
            Rgb[] en = Renderer.Frame(p, LetterLayout.Standard(Lang.En));
            Rgb[] ru = Renderer.Frame(p, LetterLayout.Standard(Lang.Ru));
            Rgb[] ua = Renderer.Frame(p, LetterLayout.Standard(Lang.Ua));
            Assert.Equal(Symbol, At(en, "BracketLeft"), "EN [");
            Assert.Equal(Letter, At(ru, "BracketLeft"), "RU х");
            Assert.Equal(Letter, At(ru, "Backquote"), "RU ё");
            Assert.Equal(Symbol, At(ua, "Backquote"), "UA apostrophe");
            Assert.Equal(Letter, At(ua, "Quote"), "UA є");
            Assert.Equal(Symbol, At(ru, "Slash"), "RU . stays a symbol");
        }

        public static void NoExtend()
        {
            Profile p = Make();
            p.Language.ExtendLetters = false;
            Assert.Equal(Symbol, At(Renderer.Frame(p, LetterLayout.Standard(Lang.Ru)), "Semicolon"), "RU ж");
        }

        public static void KeysAndIndicator()
        {
            Profile p = Make();
            p.Keys["KeyF"] = new(9, 9, 9);
            p.Language.IndicatorKey = "CapsLock";
            Rgb[] ru = Renderer.Frame(p, LetterLayout.Standard(Lang.Ru));
            Assert.Equal(new Rgb(9, 9, 9), At(ru, "KeyF"), "own colour");
            Assert.Equal(p.Language.Colors[Lang.Ru], At(ru, "CapsLock"), "indicator");
            Assert.Equal(p.Groups[KeyGroup.Special], At(ru, "Escape"), "Esc back to group");
            p.Language.IndicatorEnabled = false;
            Assert.Equal(p.Groups[KeyGroup.Special], At(Renderer.Frame(p, LetterLayout.Standard(Lang.Ru)), "CapsLock"), "off");
        }

        public static void PerLanguage()
        {
            Profile p = Make();
            var red = new Rgb(0xFF, 0, 0);
            var green = new Rgb(0, 0xFF, 0);
            var blue = new Rgb(0, 0, 0xFF);
            p.SetGroup(KeyGroup.Letters, red, Lang.Ru);
            p.SetKey("KeyQ", green, Lang.Ru);
            p.SetKey("KeyW", blue, null);
            LetterLayout ruLetters = LetterLayout.Standard(Lang.Ru);
            Rgb[] en = Renderer.Frame(p, LetterLayout.Standard(Lang.En));
            Rgb[] ru = Renderer.Frame(p, ruLetters);
            Assert.Equal(Letter, At(en, "KeyA"), "EN keeps the common letters");
            Assert.Equal(red, At(ru, "KeyA"), "RU letters");
            Assert.Equal(red, At(ru, "BracketLeft"), "RU extension uses the RU letters colour");
            Assert.Equal(green, At(ru, "KeyQ"), "RU key colour");
            Assert.Equal(blue, At(ru, "KeyW"), "common key colour beats the RU group colour");
            Assert.Equal(blue, At(en, "KeyW"), "common key colour in EN");
            p.SetKey("BracketLeft", blue, Lang.Ru);
            Assert.Equal(blue, At(Renderer.Frame(p, ruLetters), "BracketLeft"), "RU key colour beats the extension");
            Assert.True(p.HasOverrides(Lang.Ru) && !p.HasOverrides(Lang.En), "overrides tracked");
            p.ClearKey("KeyQ", Lang.Ru);
            Assert.Equal(red, At(Renderer.Frame(p, ruLetters), "KeyQ"), "RU key back to the RU group");
            p.SetGroup(KeyGroup.Letters, Letter, Lang.Ru);
            p.ClearLanguage(Lang.Ru);
            Assert.True(!p.HasOverrides(Lang.Ru), "RU cleared");
            Assert.Equal(Letter, At(Renderer.Frame(p, ruLetters), "KeyA"), "RU back to common");
            var q = new Profile();
            q.SetGroup(KeyGroup.Letters, q.Language.Colors[Lang.Ua], Lang.Ua);
            Assert.Equal(0, ColorQuality.HiddenFlashes(q).Count, "UA letters in the UA colour: the letters change, the switch shows");
            q.Groups[KeyGroup.Letters] = q.Language.Colors[Lang.Ua];
            Assert.True(ColorQuality.HiddenFlashes(q).SequenceEqual([Lang.Ua]), "same letters everywhere and the UA accent on them: hidden");
            q.Groups[KeyGroup.Letters] = new(0x00, 0x80, 0xFF);
            q.Language.Effect = LanguageEffect.Fade;
            Assert.True(ColorQuality.HiddenFlashes(q).SequenceEqual([Lang.En, Lang.Ru]), "fade: EN and RU share letter colours, UA differs");
            q.SetGroup(KeyGroup.Space, new(0xFF, 0xFF, 0xFF), Lang.En);
            Assert.Equal(1, ColorQuality.PoorColors(q).Count, "white in EN colours is reported");
            q.SetGroup(KeyGroup.Numbers, new(0xE0, 0x10, 0x00), Lang.En);
            Assert.Equal(1, ColorQuality.CleanProfile(q), "per-language tint cleaned");
            Assert.Equal(2, q.Clone(newId: true).PerLanguage.Count, "copy keeps per-language colours (UA, EN)");
        }

        public static void Caps()
        {
            Profile p = Make();
            LetterLayout ru = LetterLayout.Standard(Lang.Ru);
            Rgb caps = p.Language.CapsColor;
            Assert.Equal(p.Groups[KeyGroup.Special], At(Renderer.Frame(p, ru), "CapsLock"), "off: group colour");
            Assert.Equal(caps, At(Renderer.Frame(p, ru, capsLock: true), "CapsLock"), "key mode");
            Assert.Equal(Letter, At(Renderer.Frame(p, ru, capsLock: true), "KeyA"), "key mode leaves letters");
            p.Language.Caps = CapsIndication.Letters;
            Rgb[] f = Renderer.Frame(p, ru, capsLock: true);
            Assert.Equal(caps, At(f, "KeyA"), "letters mode");
            Assert.Equal(caps, At(f, "BracketLeft"), "RU х too");
            Assert.Equal(p.Language.Colors[Lang.Ru], At(f, "Escape"), "indicator stays");
            p.Language.Caps = CapsIndication.Off;
            Assert.Equal(Letter, At(Renderer.Frame(p, ru, capsLock: true), "KeyA"), "off");
            var q = new Profile();
            Assert.True(!ColorQuality.HiddenCaps(q), "default caps colour visible");
            q.Language.CapsColor = q.Groups[KeyGroup.Special];
            Assert.True(ColorQuality.HiddenCaps(q), "caps colour equal to the key is reported");
            foreach (Profile b in Profile.BuiltIns()) Assert.True(!ColorQuality.HiddenCaps(b), $"{b.Id}: caps visible");
        }

        public static void Effects()
        {
            var from = Enumerable.Repeat(new Rgb(0, 0, 0xFF), 87).ToArray();
            var to = Enumerable.Repeat(new Rgb(0, 0xFF, 0), 87).ToArray();
            var mask = Renderer.LetterMask(LetterLayout.Standard(Lang.En));
            var red = new Rgb(0xFF, 0, 0);
            int a = KeyMap.Get("KeyA").Led, esc = KeyMap.Get("Escape").Led, right = KeyMap.Get("ArrowRight").Led;

            var flash = new Flash(mask, red, 400);
            Assert.Equal(red, flash.Apply(from, to, 100)[a], "flash peak on a letter");
            Assert.Equal(to[esc], flash.Apply(from, to, 200)[esc], "base already new after the rise");
            Assert.Equal(to[a], flash.Apply(from, to, 400)[a], "flash ends on the new frame");

            var twice = new Flash(mask, red, 400, Pulses: 2);
            Assert.Equal(red, twice.Apply(to, to, 50)[a], "first pulse");
            Assert.True(twice.Strength(190) < 0.2, "gap between pulses");
            Assert.Equal(red, twice.Apply(to, to, 250)[a], "second pulse");

            var wave = new Wave(mask, red, 600, "Escape");
            Rgb[] early = wave.Apply(from, to, 150);
            Assert.Equal(to[esc], early[esc], "near the origin the new colour is already shown");
            Assert.Equal(from[right], early[right], "far keys still old");
            Assert.True(Enumerable.Range(0, 600).Any(ms => wave.Apply(from, to, ms)[a].R > 200), "the crest passes over A");
            Assert.True(Enumerable.Range(0, 600).All(ms => wave.Apply(from, to, ms)[right].R == 0), "no crest on non-letters");
            Assert.Equal(to[right], wave.Apply(from, to, 600)[right], "wave ends on the new frame");

            var fade = new Fade(300);
            Rgb mid = fade.Apply(from, to, 150)[a];
            Assert.True(mid.G is > 50 and < 205 && mid.B is > 50 and < 205, "fade halfway");

            Profile p = Make();
            LetterLayout ru = LetterLayout.Standard(Lang.Ru);
            Assert.True(Renderer.SwitchEffect(p, ru) is Flash { Pulses: 1 }, "default flash");
            p.Language.Effect = LanguageEffect.Wave;
            Assert.True(Renderer.SwitchEffect(p, ru) is Wave { OriginKey: "Escape" }, "wave from the indicator key");
            p.Language.Effect = LanguageEffect.DoubleFlash;
            Assert.True(Renderer.SwitchEffect(p, ru) is Flash { Pulses: 2 }, "double");
            p.Language.Effect = LanguageEffect.Fade;
            Assert.True(Renderer.SwitchEffect(p, ru) is Fade, "fade");
            p.Language.FlashEnabled = false;
            Assert.True(Renderer.SwitchEffect(p, ru) is null, "off");
        }

        public static void SceneEnds()
        {
            var from = Enumerable.Repeat(new Rgb(0, 0, 0xFF), 87).ToArray();
            var to = Enumerable.Repeat(new Rgb(0, 0xFF, 0), 87).ToArray();
            long start = 1000;
            var scene = new Scene(to, 200, new Fade(100), start, from);
            long ticks100 = System.Diagnostics.Stopwatch.Frequency / 10;
            Assert.True(scene.Animating(start + ticks100 / 2), "animating");
            Assert.Equal(from[0], scene.Render(start)[0], "starts from the old frame");
            Assert.True(!scene.Animating(start + ticks100), "done");
            Assert.Equal(to[0], scene.Render(start + ticks100)[0], "ends on the steady frame");
        }

        public static void FlashCurve()
        {
            var f = new Flash(new bool[87], new(255, 0, 0), 400);
            Assert.Equal(0.0, f.Strength(-1), "before");
            Assert.True(f.Strength(30) is > 0 and < 1, "rising");
            Assert.Equal(1.0, f.Strength(100), "hold");
            Assert.True(f.Strength(300) is > 0 and < 1, "falling");
            Assert.True(f.Strength(250) > f.Strength(350), "monotonic fall");
            Assert.Equal(0.0, f.Strength(400), "after");
        }

        public static void FlashMask()
        {
            Profile p = Make();
            LetterLayout ru = LetterLayout.Standard(Lang.Ru);
            Rgb[] steady = Renderer.Frame(p, ru);
            var flash = new Flash(Renderer.LetterMask(ru), new(255, 0, 0), 400);
            Rgb[] peak = flash.Apply(steady, 100);
            Assert.Equal(new Rgb(255, 0, 0), At(peak, "Comma"), "RU б flashes");
            Assert.Equal(At(steady, "Digit1"), At(peak, "Digit1"), "digits steady");
            Assert.Equal(At(steady, "Space"), At(peak, "Space"), "space steady");
            Assert.True(flash.Apply(steady, 400).SequenceEqual(steady), "back to steady");
        }

        public static void Colours()
        {
            Assert.Equal(new Rgb(0x12, 0xAB, 0xFF), Rgb.Parse("#12abff"), "parse");
            Assert.Equal("#12ABFF", new Rgb(0x12, 0xAB, 0xFF).ToHex(), "format");
            Assert.True(!Rgb.TryParse("#12345", out _), "short");
            Assert.Equal(new Rgb(128, 0, 0), Rgb.Lerp(Rgb.Black, new(255, 0, 0), 0.5), "lerp");
        }
    }

    internal static class ProtocolTests
    {
        public static void Chunks()
        {
            var leds = Enumerable.Range(0, 33).Select(i => (i, new Rgb(1, 2, 3))).ToList();
            List<byte[]> reports = Protocol.SetLedsRequests(leds);
            Assert.Equal(3, reports.Count, "reports");
            Assert.Equal((byte)15, reports[0][2], "first count");
            Assert.Equal((byte)3, reports[2][2], "last count");
            Assert.True(reports.All(r => r.Length == 65 && r[0] == 0 && r[1] == Protocol.SetLeds), "framing");
            Assert.Throws<ArgumentOutOfRangeException>(() => Protocol.SetLedsRequests([(87, Rgb.Black)]), "index");
            Assert.Equal((byte)0, Protocol.SetModeRequest(new(41, 1, 2, 3, 4))[7], "never EEPROM");
        }

        public static void Replies()
        {
            var reply = new byte[65];
            reply[1] = Protocol.GetModeInfo;
            reply[64] = Protocol.EndOfMessage;
            Protocol.Payload(reply, Protocol.GetModeInfo);
            Assert.Throws<ProtocolException>(() => Protocol.Payload(reply, Protocol.GetLedInfo), "wrong command");
            reply[63] = Protocol.Failure;
            Assert.Throws<ProtocolException>(() => Protocol.Payload(reply, Protocol.GetModeInfo), "failure");
            reply[63] = 0;
            reply[1] = Protocol.SetMode;
            Assert.Throws<ProtocolException>(() => Protocol.Payload(reply, Protocol.SetMode), "set mode needs success");
            Assert.Throws<ProtocolException>(() => Protocol.Payload(new byte[64], Protocol.GetModeInfo), "length");
        }
    }

    internal static class SessionTests
    {
        private static DeviceSession Open(FakeKeyboard kb) => DeviceSession.Open(kb, kb.Enumerate().First(DeviceSession.Matches));

        public static void Handshake()
        {
            var kb = new FakeKeyboard();
            using DeviceSession s = Open(kb);
            Assert.Equal("v1.0.0-beta.3", s.Info.Firmware, "firmware");
            Assert.Equal("K8", s.Info.Product, "product");
            Assert.Equal((byte)3, s.Previous.Mode, "previous mode");
            Assert.Equal(0, kb.SetModeReports + kb.SetLedsReports, "handshake changes nothing");
        }

        public static void Diff()
        {
            var kb = new FakeKeyboard();
            using DeviceSession s = Open(kb);
            var frame = Enumerable.Repeat(new Rgb(10, 20, 30), 87).ToArray();
            s.Show(frame, 200);
            Assert.Equal(Protocol.DirectMode, kb.Mode, "direct");
            Assert.Equal((byte)200, kb.Value, "brightness");
            Assert.Equal(6, kb.SetLedsReports, "full frame in 6 reports");
            Assert.True(kb.Direct.All(c => c == new Rgb(10, 20, 30)), "all set");
            frame[5] = new(1, 1, 1);
            s.Show(frame, 200);
            Assert.Equal(7, kb.SetLedsReports, "one more report");
            s.Show(frame, 200);
            Assert.Equal(7, kb.SetLedsReports, "nothing for an identical frame");
            Assert.Equal(1, kb.SetModeReports, "mode sent once");
            Assert.Equal(0, kb.EepromWrites, "volatile");
        }

        public static void Brightness()
        {
            var kb = new FakeKeyboard();
            using DeviceSession s = Open(kb);
            var frame = new Rgb[87];
            s.Show(frame, 100);
            s.Show(frame, 50);
            Assert.Equal(2, kb.SetModeReports, "mode resent");
            Assert.Equal((byte)50, kb.Value, "value");
            Assert.Equal((byte)10, kb.Hue, "hue kept");
        }

        public static void Restore()
        {
            var kb = new FakeKeyboard();
            Rgb[] before = (Rgb[])kb.Direct.Clone();
            using DeviceSession s = Open(kb);
            s.Show(Enumerable.Repeat(new Rgb(9, 9, 9), 87).ToArray(), 200);
            s.Restore();
            Assert.Equal((byte)3, kb.Mode, "mode back");
            Assert.Equal((byte)150, kb.Value, "brightness back");
            Assert.True(kb.Direct.SequenceEqual(before), "colours back");
            Assert.Equal(0, kb.EepromWrites, "volatile");
        }

        public static void Geometry()
        {
            var kb = new FakeKeyboard { WrongGeometry = true };
            Assert.Throws<ProtocolException>(() => Open(kb), "geometry");
            Assert.Equal(0, kb.SetModeReports + kb.SetLedsReports, "nothing written");
        }

        public static void Version()
        {
            var kb = new FakeKeyboard { ProtocolVersion = 0x0C };
            Assert.Throws<ProtocolException>(() => Open(kb), "version");
        }

        public static void Stale()
        {
            var kb = new FakeKeyboard { StaleRepliesBeforeAnswer = 2 };
            using DeviceSession s = Open(kb);
            Assert.Equal((byte)3, s.ReadMode().Mode, "answer after stale replies");
        }

        public static void Silent()
        {
            var kb = new FakeKeyboard { Silent = true };
            Assert.Throws<ProtocolException>(() => Open(kb), "no reply");
        }
    }

    internal static class StoreTests
    {
        private static string TempFolder() => Directory.CreateTempSubdirectory("k8lighting-").FullName;

        public static void AppRules()
        {
            string folder = TempFolder();
            try
            {
                var store = new ProfileStore(folder);
                var settings = new AppSettings();
                settings.AppRules.Add(new AppRule { Exe = "Game.exe", ProfileId = "game1" });
                store.SaveSettings(settings);
                File.WriteAllText(Path.Combine(folder, "settings.json"),
                    File.ReadAllText(Path.Combine(folder, "settings.json")).Replace("\"Game.exe\"", "\"C:\\\\Games\\\\Game.exe\"", StringComparison.Ordinal)
                        .Replace("\"appRules\": [", "\"appRules\": [ {\"exe\":\"\",\"profileId\":\"x\"}, null,", StringComparison.Ordinal));
                AppSettings back = store.LoadSettings();
                Assert.Equal(1, back.AppRules.Count, "bad rules dropped");
                Assert.Equal("game1", back.ProfileFor("GAME.EXE"), "file name, any case");
                Assert.Equal(null, back.ProfileFor("other.exe"), "no rule");
                Assert.True(back.BlankOnDisplayOff && back.BlankOnSleep, "blank by default");
                Assert.True(!File.ReadAllText(Path.Combine(folder, "settings.json")).Contains("blankWhenIdle", StringComparison.Ordinal), "old switch not written");
                File.WriteAllText(Path.Combine(folder, "settings.json"), "{\"blankWhenIdle\": false}");
                AppSettings old = store.LoadSettings();
                Assert.True(!old.BlankOnDisplayOff && !old.BlankOnSleep && old.BlankWhenIdle is null, "0.4 'off' carried over");
                File.WriteAllText(Path.Combine(folder, "settings.json"), "{\"blankWhenIdle\": true}");
                Assert.True(store.LoadSettings().BlankOnDisplayOff, "0.4 'on' keeps defaults");
                Profile game = Profile.GameTemplate("G");
                Assert.Equal(new Rgb(0xFF, 0, 0), game.Keys["KeyW"], "WASD lit");
                Assert.True(!game.Language.FlashEnabled, "no letter effect in games");
                Assert.Equal(0, ColorQuality.PoorColors(game).Count, "game colours calm");
                foreach (GameTemplate t in GameTemplates.All)
                {
                    Profile g = t.Build(t.Name);
                    g.Normalize();
                    Assert.Equal(0, ColorQuality.PoorColors(g).Count, $"{t.Id}: calm colours");
                    Assert.True(g.Keys.Count >= 8 && g.Keys.Keys.All(k => KeyMap.TryGet(k, out _)), $"{t.Id}: known keys");
                    Assert.True(!g.Language.FlashEnabled && g.Language.IndicatorEnabled, $"{t.Id}: no effects, Esc indicator kept");
                }
                Assert.Equal(new Rgb(0, 0xFF, 0xFF), GameTemplates.All.Single(t => t.Id == "minecraft").Build("M").Keys["Digit9"], "Minecraft hotbar 9");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        public static void PerLanguage()
        {
            string folder = TempFolder();
            try
            {
                var store = new ProfileStore(folder);
                var p = new Profile { Name = "Langs" };
                p.SetGroup(KeyGroup.Letters, new(0xFF, 0, 0), Lang.Ru);
                p.SetKey("KeyA", new(0, 0, 0xFF), Lang.Ua);
                store.SaveProfile(p);
                Profile back = store.LoadProfiles().Single();
                Assert.Equal(new Rgb(0xFF, 0, 0), back.GroupColor(KeyGroup.Letters, Lang.Ru), "RU group");
                Assert.Equal(new Rgb(0, 0, 0xFF), back.KeyColor(KeyMap.Get("KeyA"), Lang.Ua), "UA key");
                Assert.True(!back.HasOverrides(Lang.En), "EN has none");
                File.WriteAllText(Path.Combine(folder, "profiles", back.Id + ".json"),
                    "{\"id\":\"" + back.Id + "\",\"name\":\"X\",\"perLanguage\":{\"Ru\":{\"keys\":{\"Nope\":\"#FF0000\"}},\"En\":{\"groups\":{\"Letters\":\"#00FF00\"}}}}");
                Profile repaired = store.LoadProfiles().Single();
                Assert.True(!repaired.HasOverrides(Lang.Ru), "unknown key dropped, empty set removed");
                Assert.Equal(new Rgb(0, 0xFF, 0), repaired.GroupColor(KeyGroup.Letters, Lang.En), "EN group kept");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        public static void RoundTrip()
        {
            string folder = TempFolder();
            try
            {
                var store = new ProfileStore(folder);
                Assert.Equal(3, store.LoadProfiles().Count, "built-ins when empty");
                var p = new Profile { Name = "  Mine  ", Brightness = 77 };
                p.Keys["KeyQ"] = new(1, 2, 3);
                p.Language.Colors[Lang.Ua] = new(4, 5, 6);
                p.Language.IndicatorKey = "Tab";
                store.SaveProfile(p);
                Profile back = store.LoadProfiles().Single();
                Assert.Equal("Mine", back.Name, "name trimmed");
                Assert.Equal((byte)77, back.Brightness, "brightness");
                Assert.Equal(new Rgb(1, 2, 3), back.Keys["KeyQ"], "key colour");
                Assert.Equal(new Rgb(4, 5, 6), back.Language.Colors[Lang.Ua], "language colour");
                Assert.Equal("Tab", back.Language.IndicatorKey, "indicator key");
                string text = File.ReadAllText(Path.Combine(folder, "profiles", p.Id + ".json"));
                Assert.True(text.Contains("\"#010203\"", StringComparison.Ordinal), "hex colours in JSON");

                File.WriteAllText(Path.Combine(folder, "profiles", "x.json"),
                    "{\"name\":\"X\",\"keys\":{\"Nope\":\"#000000\"},\"language\":{\"indicatorKey\":\"Nope\",\"flashMs\":99999}}");
                Profile repaired = store.LoadProfiles().Single(q => q.Name == "X");
                Assert.Equal(0, repaired.Keys.Count, "unknown key dropped");
                Assert.Equal("Escape", repaired.Language.IndicatorKey, "indicator repaired");
                Assert.Equal(LanguageStyle.MaxFlashMs, repaired.Language.FlashMs, "flash clamped");
                Assert.Equal(8, repaired.Groups.Count, "groups filled");

                var settings = new AppSettings { ActiveProfile = p.Id, StartMinimized = true };
                store.SaveSettings(settings);
                Assert.Equal(p.Id, store.LoadSettings().ActiveProfile, "settings");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        public static void Corrupt()
        {
            string folder = TempFolder();
            try
            {
                Directory.CreateDirectory(Path.Combine(folder, "profiles"));
                File.WriteAllText(Path.Combine(folder, "profiles", "bad.json"), "{ not json");
                File.WriteAllText(Path.Combine(folder, "profiles", "badcolor.json"), "{\"groups\":{\"Letters\":\"red\"}}");
                var warnings = new List<string>();
                List<Profile> profiles = new ProfileStore(folder).LoadProfiles(warnings.Add);
                Assert.Equal(2, warnings.Count, "warnings");
                Assert.Equal(3, profiles.Count, "built-ins instead");
                File.WriteAllText(Path.Combine(folder, "settings.json"), "garbage");
                Assert.Equal("classic", new ProfileStore(folder).LoadSettings().ActiveProfile, "default settings");
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }

    internal static class EngineTests
    {
        private static Scene SceneOf(Rgb color, byte brightness = 200) =>
            new(Enumerable.Repeat(color, 87).ToArray(), brightness);

        public static void Lifecycle()
        {
            var kb = new FakeKeyboard();
            Rgb[] before = (Rgb[])kb.Direct.Clone();
            var engine = new LightingEngine(kb);
            engine.Show(SceneOf(new(5, 5, 5)));
            engine.Start();
            Assert.Eventually(() => kb.Direct.All(c => c == new Rgb(5, 5, 5)), "frame shown");
            Assert.Equal(EngineState.Connected, engine.Status.State, "connected");
            engine.Dispose();
            Assert.True(kb.Direct.SequenceEqual(before), "restored on exit");
            Assert.Equal((byte)3, kb.Mode, "mode restored");
        }

        public static void Reconnect()
        {
            var kb = new FakeKeyboard();
            using var engine = new LightingEngine(kb);
            engine.Show(SceneOf(new(5, 5, 5)));
            engine.Start();
            Assert.Eventually(() => engine.Status.State == EngineState.Connected, "first connect");
            kb.Present = false;
            engine.Show(SceneOf(new(6, 6, 6)));
            Assert.Eventually(() => engine.Status.State is EngineState.Error or EngineState.Searching, "lost");
            kb.Present = true;
            Assert.Eventually(() => kb.Direct.All(c => c == new Rgb(6, 6, 6)), "shown after replug", 8000);
            Assert.Equal(2, kb.OpenCount, "opened twice");
        }

        public static void TakeOver()
        {
            var kb = new FakeKeyboard();
            using var engine = new LightingEngine(kb);
            engine.Show(SceneOf(new(5, 5, 5)));
            engine.Start();
            Assert.Eventually(() => kb.Mode == Protocol.DirectMode, "direct");
            lock (kb) kb.Mode = 7; // e.g. Fn+4 loaded a profile with an effect
            Assert.Eventually(() => engine.Status.State == EngineState.KeyboardTookOver, "noticed", 6000);
            Assert.Equal((byte)7, kb.Mode, "user's mode kept");
            Assert.True(engine.Paused, "paused");
        }

        public static void PauseResume()
        {
            var kb = new FakeKeyboard();
            using var engine = new LightingEngine(kb);
            engine.Show(SceneOf(new(5, 5, 5)));
            engine.Start();
            Assert.Eventually(() => kb.Mode == Protocol.DirectMode, "direct");
            engine.Pause();
            Assert.Eventually(() => engine.Status.State == EngineState.Paused && kb.Mode == 3, "restored on pause");
            engine.Resume();
            Assert.Eventually(() => kb.Mode == Protocol.DirectMode && kb.Direct.All(c => c == new Rgb(5, 5, 5)), "retaken");
        }
    }
}

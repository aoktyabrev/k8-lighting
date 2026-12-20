// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Diagnostics;
using K8Lighting.Core;
using K8Lighting.Windows;

namespace K8Lighting.App;

/// <summary>
/// Application state on the UI thread: profiles, the active language and what
/// the keyboard should show. Engine and layout events are marshalled here.
/// </summary>
internal sealed class Controller : IDisposable
{
    private readonly Control _ui;
    private readonly LayoutMonitor? _monitor;
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 600 };
    private readonly Dictionary<Lang, LetterLayout> _letters = [];
    private readonly HashSet<Profile> _dirty = [];
    private bool _settingsDirty;
    private readonly System.Windows.Forms.Timer _capsTimer = new() { Interval = 100 };
    private readonly HashSet<string> _blank = new(StringComparer.Ordinal);
    private readonly bool _live;
    private Profile? _appProfile;
    private Scene? _lastScene;
    private long _lastSwitch;
    private Lang? _previewLang;
    private readonly System.Windows.Forms.Timer _previewTimer = new();
    private readonly System.Windows.Forms.Timer _hintTimer = new() { Interval = 30 };
    private readonly System.Windows.Forms.Timer _hintPreviewTimer = new() { Interval = 2500 };
    private bool _hintsDirty;
    private Mods _mods;
    private long _modsSince;
    private bool _hintShown;
    private (Mods Mods, IReadOnlyCollection<string> Keys)? _hintPreview;
    private (Effect Effect, long Start, Rgb[]? From)? _switch;

    /// <summary>Shortcut hints and their sets.</summary>
    public HintOptions Hints { get; }

    /// <summary>The profile on the keyboard: the program's profile while one applies, else the chosen one.</summary>
    public Profile Shown => _appProfile ?? Active;

    /// <summary>The program whose rule chose <see cref="Shown"/>, or null.</summary>
    public string? AppProfileFor { get; private set; }

    public bool CapsLock { get; private set; }

    /// <summary>Programs recently in the foreground (file names, newest first), for adding rules.</summary>
    public List<string> RecentApps { get; } = [];

    public event Action? ShownChanged;

    public ProfileStore Store { get; }
    public AppSettings Settings { get; }
    public List<Profile> Profiles { get; }
    public Profile Active { get; private set; }
    public LightingEngine Engine { get; }
    public Lang Language { get; private set; } = Lang.En;

    public event Action? LanguageChanged;
    public event Action<EngineStatus>? StatusChanged;
    public event Action? ProfileChanged;
    public event Action<string>? Warning;

    public Controller(Control ui, ProfileStore store, IHidProvider hid, bool live)
    {
        _ui = ui;
        Store = store;
        Settings = store.LoadSettings();
        var warnings = new List<string>();
        Profiles = store.LoadProfiles(warnings.Add);
        // Built-ins saved with older factory colours (e.g. white) get the current ones.
        foreach (Profile p in Profiles.Where(p => p.UpgradeBuiltIn())) _dirty.Add(p);
        if (_dirty.Count > 0) _saveTimer.Start();
        LocalizeBuiltIns();
        Active = Profiles.FirstOrDefault(p => p.Id == Settings.ActiveProfile) ?? Profiles[0];
        Hints = store.LoadHints(warnings.Add);
        Engine = new LightingEngine(hid);
        Engine.StatusChanged += status => Post(() => StatusChanged?.Invoke(status));
        Engine.BrightnessChangedOnKeyboard += value => Post(() =>
        {
            Shown.Brightness = value;
            _dirty.Add(Shown);
            Edited(flash: false);
        });
        _live = live;
        _saveTimer.Tick += (_, _) => SaveNow();
        _hintPreviewTimer.Tick += (_, _) =>
        {
            _hintPreviewTimer.Stop();
            _hintPreview = null;
            Update(flash: false, fadeMs: 150);
        };
        _previewTimer.Tick += (_, _) =>
        {
            _previewTimer.Stop();
            _previewLang = null;
            Update(flash: false, fadeMs: 300);
        };
        if (live)
        {
            _monitor = new LayoutMonitor();
            _monitor.Changed += (lang, hkl) => Post(() => OnLayout(lang, hkl));
            _monitor.AppChanged += app => Post(() => OnApp(app));
            CapsLock = Control.IsKeyLocked(Keys.CapsLock);
            _capsTimer.Tick += (_, _) => SetCaps(Control.IsKeyLocked(Keys.CapsLock));
            _hintTimer.Tick += (_, _) => PollModifiers();
            Microsoft.Win32.SystemEvents.SessionSwitch += OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerMode;
            nint hkl = LayoutMonitor.Current();
            if (Languages.FromHkl(hkl) is Lang lang)
            {
                Language = lang;
                _letters[lang] = WindowsLetters.Resolve(lang, hkl);
            }
        }
        foreach (string warning in warnings) Post(() => Warning?.Invoke(warning));
    }

    public void Start()
    {
        Update(flash: false);
        Engine.Start();
        _monitor?.Start();
        if (_live) _capsTimer.Start();
        HintsEdited(save: false);
    }

    // ---- shortcut hints ----------------------------------------------------

    private bool HintsWanted => Hints.Enabled && Shown.Hints;

    /// <summary>After the hint options or sets change: apply and save them shortly.</summary>
    public void HintsEdited(bool save = true)
    {
        Hints.Normalize();
        _hintTimer.Enabled = _live && HintsWanted;
        if (!_hintTimer.Enabled) HideHints();
        if (save)
        {
            _hintsDirty = true;
            _saveTimer.Stop();
            _saveTimer.Start();
        }
        if (_hintShown || _hintPreview is not null) Update(flash: false);
    }

    private void HideHints()
    {
        _mods = Mods.None;
        if (!_hintShown) return;
        _hintShown = false;
        Update(flash: false, fadeMs: 120);
    }

    /// <summary>
    /// Hints appear once the same modifiers have been held for the delay, so quick
    /// shortcuts never light them; changing modifiers while they show updates them at once.
    /// </summary>
    private void PollModifiers()
    {
        if (!HintsWanted || Blanked)
        {
            HideHints();
            return;
        }
        Mods held = ModifierState.Held();
        long now = Stopwatch.GetTimestamp();
        if (held != _mods)
        {
            _mods = held;
            _modsSince = now;
            if (!_hintShown) return;
            if (held == Mods.None || Hints.KeysFor(_foreground, held).Count == 0)
            {
                _hintShown = false;
                Update(flash: false, fadeMs: 120);
            }
            else Update(flash: false);
            return;
        }
        if (_hintShown || held == Mods.None) return;
        if (Stopwatch.GetElapsedTime(_modsSince, now).TotalMilliseconds < Hints.DelayMs) return;
        if (Hints.KeysFor(_foreground, held).Count == 0) return;
        _hintShown = true;
        Update(flash: false, fadeMs: 80);
    }

    /// <summary>Shows <paramref name="keys"/> as hints for <paramref name="mods"/> on the keyboard for a moment.</summary>
    public void PreviewHint(Mods mods, IReadOnlyCollection<string> keys)
    {
        _hintPreviewTimer.Stop();
        _hintPreview = (mods, keys);
        Update(flash: false, fadeMs: 80);
        _hintPreviewTimer.Start();
    }

    private (Mods Mods, IReadOnlyCollection<string> Keys)? CurrentHint()
    {
        if (_hintPreview is not null) return _hintPreview;
        if (!_hintShown || !HintsWanted) return null;
        IReadOnlyCollection<string> keys = Hints.KeysFor(_foreground, _mods);
        return keys.Count == 0 ? null : (_mods, keys);
    }

    private static int IndicatorLed(Profile p) =>
        p.Language.IndicatorEnabled && KeyMap.TryGet(p.Language.IndicatorKey, out Key k) ? k.Led : -1;

    /// <summary>The colours <paramref name="keys"/> as hints would give the shown profile, for the on-screen layout.</summary>
    public Rgb[] HintFrame(Mods mods, IReadOnlyCollection<string> keys) =>
        HintRenderer.Apply(Renderer.Frame(Shown, Letters(Language), CapsLock), Hints, mods, keys, IndicatorLed(Shown));

    // The lock screen needs the lighting: the keys cannot be read without it.
    // Locking alone never blanks; unlocking only clears a blank that missed its event.
    private void OnSessionSwitch(object? sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason is Microsoft.Win32.SessionSwitchReason.SessionUnlock or Microsoft.Win32.SessionSwitchReason.ConsoleConnect)
            Post(() => SetBlank(Display, false));
    }

    private void OnPowerMode(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.Suspend) Post(() => SetBlank(Sleep, true));
        else if (e.Mode == Microsoft.Win32.PowerModes.Resume)
            Post(() =>
            {
                // Waking turns the screen on, also at the lock screen.
                SetBlank(Sleep, false);
                SetBlank(Display, false);
            });
    }

    public const string Display = "display", Sleep = "sleep";

    /// <summary>Turns the lighting off for <paramref name="reason"/> (screen off, sleep) and back on.</summary>
    public void SetBlank(string reason, bool on)
    {
        bool before = _blank.Count > 0;
        bool allowed = reason == Display ? Settings.BlankOnDisplayOff : Settings.BlankOnSleep;
        if (on && allowed) _blank.Add(reason);
        else _blank.Remove(reason);
        if ((_blank.Count > 0) != before) Update(flash: false, fadeMs: 400);
    }

    /// <summary>After the blank settings change: lift blanks that are no longer wanted.</summary>
    public void BlankSettingsChanged()
    {
        if (!Settings.BlankOnDisplayOff) SetBlank(Display, false);
        if (!Settings.BlankOnSleep) SetBlank(Sleep, false);
        SettingsEdited();
    }

    public bool Blanked => _blank.Count > 0;

    private void SetCaps(bool on)
    {
        if (on == CapsLock) return;
        CapsLock = on;
        if (Shown.Language.Caps != CapsIndication.Off) Update(flash: false, fadeMs: 120);
    }

    private void OnApp(string? app)
    {
        string self = ProfileStore.FileName(Environment.ProcessPath ?? "");
        if (app is not null && !string.Equals(app, self, StringComparison.OrdinalIgnoreCase))
        {
            RecentApps.RemoveAll(a => string.Equals(a, app, StringComparison.OrdinalIgnoreCase));
            RecentApps.Insert(0, app);
            if (RecentApps.Count > 20) RecentApps.RemoveAt(RecentApps.Count - 1);
        }
        ApplyAppRule(app);
    }

    private string? _foreground;

    /// <summary>Re-evaluates the program rules, e.g. after they were edited.</summary>
    public void ApplyAppRule(string? app = null)
    {
        if (app is not null) _foreground = app;
        else app = _foreground;
        string? id = Settings.ProfileFor(app);
        Profile? profile = id is null ? null : Profiles.FirstOrDefault(p => p.Id == id);
        if (profile == Active) profile = null;
        if (profile == _appProfile) return;
        _appProfile = profile;
        AppProfileFor = profile is null ? null : app;
        _hintTimer.Enabled = _live && HintsWanted;
        Update(flash: false, fadeMs: 250);
        ShownChanged?.Invoke();
    }

    private void Post(Action action)
    {
        if (_ui.IsDisposed) return;
        try
        {
            _ui.BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // The window is closing.
        }
    }

    private void LocalizeBuiltIns()
    {
        // Built-in names in any interface language (or the factory English) follow the current one;
        // a name the user typed is kept.
        Strings s = Strings.Current;
        foreach (Profile p in Profiles)
        {
            (string Factory, Func<Strings, string> Name)? builtIn = p.Id switch
            {
                "classic" => ("Classic", t => t.ClassicName),
                "night" => ("Night", t => t.NightName),
                "contrast" => ("Contrast", t => t.ContrastName),
                _ => null,
            };
            if (builtIn is not var (factory, name)) continue;
            if (p.Name == factory || Strings.All.Any(t => name(t) == p.Name))
            {
                if (p.Name != name(s)) _dirty.Add(p);
                p.Name = name(s);
            }
        }
    }

    public LetterLayout Letters(Lang lang)
    {
        if (!_letters.TryGetValue(lang, out LetterLayout? letters))
        {
            letters = OperatingSystem.IsWindows() ? WindowsLetters.Resolve(lang) : LetterLayout.Standard(lang);
            _letters[lang] = letters;
        }
        return letters;
    }

    /// <summary>The colours of the profile being edited, for the on-screen layout.</summary>
    public Rgb[] Frame(Lang lang) => Renderer.Frame(Active, Letters(lang));

    private void OnLayout(Lang lang, nint hkl)
    {
        if (_previewLang is not null)
        {
            _previewTimer.Stop();
            _previewLang = null;
        }
        _letters[lang] = WindowsLetters.Resolve(lang, hkl);
        bool changed = lang != Language;
        Language = lang;
        if (!changed) return;
        Update(flash: true);
        LanguageChanged?.Invoke();
    }

    /// <summary>
    /// Recomputes the keyboard picture. With <paramref name="flash"/> the change runs
    /// the profile's language effect; with <paramref name="fadeMs"/> it fades. Effects
    /// start from what the keyboard shows at this moment, so a switch during an
    /// effect continues smoothly.
    /// </summary>
    public void Update(bool flash, int fadeMs = 0)
    {
        long now = Stopwatch.GetTimestamp();
        Profile shown = Shown;
        LetterLayout letters = Letters(_previewLang ?? Language);
        Rgb[] steady = Blanked ? new Rgb[KeyMap.Count] : Renderer.Frame(shown, letters, CapsLock);
        Effect? effect = null;
        Rgb[]? from = _lastScene?.Render(now);
        long start = now;
        if (flash && !Blanked)
        {
            effect = Renderer.SwitchEffect(shown, letters);
            // Switching back and forth quickly: no accent, just a short fade.
            if (effect is not null && _lastSwitch != 0 && Stopwatch.GetElapsedTime(_lastSwitch, now).TotalMilliseconds < Settings.QuickSwitchMs)
                effect = new Fade(150);
            _lastSwitch = now;
            _switch = effect is null ? null : (effect, now, from);
        }
        else if (_switch is var (running, since, before) && !Blanked &&
                 Stopwatch.GetElapsedTime(since, now).TotalMilliseconds < running.DurationMs)
        {
            // A language switch effect still running (e.g. Alt+Shift released) plays to its end over the new picture.
            (effect, start, from) = (running, since, before);
        }
        else
        {
            _switch = null;
            if (fadeMs > 0) effect = new Fade(fadeMs);
        }
        if (!Blanked && CurrentHint() is var (mods, keys))
        {
            int keep = IndicatorLed(shown);
            Rgb[] hinted = HintRenderer.Apply(steady, Hints, mods, keys, keep);
            if (Hints.Style == HintStyle.Blink && _switch is null)
            {
                effect = new Blink(HintRenderer.Mask(keys), HintRenderer.Apply(steady, Hints, mods, [], keep), Hints.BlinkMs);
                start = now;
                from = null;
            }
            steady = hinted;
        }
        _lastScene = new Scene(steady, shown.Brightness, effect, start, effect is null ? null : from);
        Engine.Show(_lastScene);
    }

    /// <summary>
    /// Shows on the keyboard the switch to <paramref name="lang"/> with the current
    /// profile's effect, holds it briefly, then returns to the active language.
    /// </summary>
    public void PreviewSwitch(Lang lang)
    {
        _previewTimer.Stop();
        _previewLang = lang;
        _lastSwitch = 0;
        Update(flash: true);
        _previewTimer.Interval = Math.Max(Shown.Language.FlashMs, 150) + 1500;
        _previewTimer.Start();
    }

    /// <summary>Call after changing <see cref="Active"/>; applies it and saves it shortly.</summary>
    public void Edited(bool flash = false)
    {
        _hintTimer.Enabled = _live && HintsWanted;
        Update(flash);
        _dirty.Add(Active);
        _saveTimer.Stop();
        _saveTimer.Start();
        ProfileChanged?.Invoke();
    }

    public void Activate(Profile profile)
    {
        if (_appProfile == profile)
        {
            _appProfile = null;
            AppProfileFor = null;
            ShownChanged?.Invoke();
        }
        Active = profile;
        Settings.ActiveProfile = profile.Id;
        _settingsDirty = true;
        Edited();
    }

    public Profile Add(Profile profile)
    {
        profile.Normalize();
        Profiles.Add(profile);
        _dirty.Add(profile);
        Activate(profile);
        return profile;
    }

    public void Remove(Profile profile)
    {
        if (Profiles.Count <= 1) return;
        int index = Profiles.IndexOf(profile);
        Profiles.Remove(profile);
        _dirty.Remove(profile);
        if (Settings.AppRules.RemoveAll(r => r.ProfileId == profile.Id) > 0) SettingsEdited();
        if (_appProfile == profile) _appProfile = null;
        try
        {
            Store.DeleteProfile(profile);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warning?.Invoke(string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Current.SaveFailed, e.Message));
        }
        Activate(Profiles[Math.Clamp(index, 0, Profiles.Count - 1)]);
    }

    /// <summary>Gives a built-in profile its factory colours and settings back.</summary>
    public void ResetBuiltIn()
    {
        if (Profile.BuiltIn(Active.Id) is not Profile factory) return;
        Active.ResetTo(factory);
        Active.Name = factory.Name;
        LocalizeBuiltIns();
        Edited();
    }

    public void SettingsEdited()
    {
        _settingsDirty = true;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveNow()
    {
        _saveTimer.Stop();
        try
        {
            foreach (Profile p in _dirty.ToList())
            {
                // Built-ins are saved too, so edits to them are kept.
                if (Profiles.Contains(p)) Store.SaveProfile(p);
                _dirty.Remove(p);
            }
            if (_hintsDirty)
            {
                Store.SaveHints(Hints);
                _hintsDirty = false;
            }
            if (_settingsDirty)
            {
                Store.SaveSettings(Settings);
                _settingsDirty = false;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warning?.Invoke(string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Current.SaveFailed, e.Message));
        }
    }

    private bool _disposed;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_live)
        {
            Microsoft.Win32.SystemEvents.SessionSwitch -= OnSessionSwitch;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerMode;
        }
        _capsTimer.Dispose();
        _previewTimer.Dispose();
        _hintTimer.Dispose();
        _hintPreviewTimer.Dispose();
        _monitor?.Dispose();
        SaveNow();
        _saveTimer.Dispose();
        Engine.Dispose();
    }
}

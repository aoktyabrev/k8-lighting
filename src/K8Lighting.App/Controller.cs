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
    }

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
        Strings s = Strings.Current;
        foreach (Profile p in Profiles)
        {
            p.Name = (p.Id, p.Name) switch
            {
                ("classic", "Classic") => s.ClassicName,
                ("night", "Night") => s.NightName,
                ("contrast", "Contrast") => s.ContrastName,
                _ => p.Name,
            };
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
        if (flash && !Blanked)
        {
            effect = Renderer.SwitchEffect(shown, letters);
            // Switching back and forth quickly: no accent, just a short fade.
            if (effect is not null && _lastSwitch != 0 && Stopwatch.GetElapsedTime(_lastSwitch, now) < TimeSpan.FromMilliseconds(300))
                effect = new Fade(150);
            _lastSwitch = now;
        }
        else if (fadeMs > 0) effect = new Fade(fadeMs);
        Rgb[]? from = _lastScene?.Render(now);
        _lastScene = new Scene(steady, shown.Brightness, effect, now, effect is null ? null : from);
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
        _monitor?.Dispose();
        SaveNow();
        _saveTimer.Dispose();
        Engine.Dispose();
    }
}

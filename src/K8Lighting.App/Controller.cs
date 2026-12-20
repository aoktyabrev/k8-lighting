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
            Active.Brightness = value;
            Edited(flash: false);
        });
        _saveTimer.Tick += (_, _) => SaveNow();
        if (live)
        {
            _monitor = new LayoutMonitor();
            _monitor.Changed += (lang, hkl) => Post(() => OnLayout(lang, hkl));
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

    public Rgb[] Frame(Lang lang) => Renderer.Frame(Active, Letters(lang));

    private void OnLayout(Lang lang, nint hkl)
    {
        _letters[lang] = WindowsLetters.Resolve(lang, hkl);
        bool changed = lang != Language;
        Language = lang;
        if (!changed) return;
        Update(flash: Active.Language.FlashEnabled);
        LanguageChanged?.Invoke();
    }

    /// <summary>Recomputes the keyboard picture; with <paramref name="flash"/> the letters flash once.</summary>
    public void Update(bool flash)
    {
        LetterLayout letters = Letters(Language);
        Rgb[] steady = Renderer.Frame(Active, letters);
        Flash? effect = flash
            ? new Flash(Renderer.LetterMask(letters), Active.Language.Colors.GetValueOrDefault(Language), Active.Language.FlashMs)
            : null;
        Engine.Show(new Scene(steady, Active.Brightness, effect, Stopwatch.GetTimestamp()));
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
        _monitor?.Dispose();
        SaveNow();
        _saveTimer.Dispose();
        Engine.Dispose();
    }
}

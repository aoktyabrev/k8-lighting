// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Globalization;
using System.Runtime.InteropServices;
using K8Lighting.Core;
using K8Lighting.Windows;

namespace K8Lighting.App;

internal sealed partial class MainForm : Form
{
    private static readonly Strings S = Strings.Current;
    private readonly Controller _app;
    private readonly bool _live;
    private bool _allowShow, _exiting, _updating;
    private Lang? _preview;

    private readonly KeyboardView _keyboard = new() { Dock = DockStyle.Fill };
    private readonly ListBox _profiles = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _status = new() { AutoSize = true, Anchor = AnchorStyles.Left, Padding = new(4, 0, 0, 0) };
    private readonly Panel _statusDot = new() { Size = new(14, 14), Anchor = AnchorStyles.Left, Margin = new(8, 0, 0, 0) };
    private readonly Label _language = new() { AutoSize = true, Anchor = AnchorStyles.Left, Font = new Font("Segoe UI", 11f, FontStyle.Bold), Padding = new(6, 2, 6, 2), Margin = new(16, 0, 0, 0) };
    private readonly Button _pause = new() { AutoSize = true, Anchor = AnchorStyles.Right };
    private readonly Dictionary<KeyGroup, Button> _groupButtons = [];
    private readonly GroupBox _indicationBox = new() { Text = S.LanguageIndication, Width = 345, AutoSize = true, Padding = new(8) };
    private readonly GroupBox _langBox = new() { Width = 345, AutoSize = true, Padding = new(8) };
    private readonly GroupBox _brightBox = new() { Text = S.Brightness, Width = 345, Height = 90, Padding = new(8) };
    private readonly Button _langColor = new() { Width = 132, Height = 26, FlatStyle = FlatStyle.Flat, Margin = new(3) };
    private readonly Label _langHint = new() { AutoSize = true, MaximumSize = new(320, 0), ForeColor = SystemColors.GrayText };
    private readonly CheckBox _lettersAsLang = new() { AutoSize = true };
    private readonly Button _langPreview = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(4, 1, 4, 1) };
    private readonly Label _selected = new() { AutoSize = true, MaximumSize = new(300, 0) };
    private readonly TrackBar _brightness = new() { Minimum = 0, Maximum = 255, TickFrequency = 32, Dock = DockStyle.Top, Height = 36 };
    private readonly Label _brightnessValue = new() { AutoSize = true };
    private readonly CheckBox _extend = new() { AutoSize = true, Text = S.ExtendLetters };
    private readonly CheckBox _indicator = new() { AutoSize = true, Text = S.IndicatorKey };
    private readonly ComboBox _indicatorKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 165 };
    private readonly CheckBox _flash = new() { AutoSize = true, Text = S.Flash };
    private readonly ComboBox _effect = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly ComboBox _caps = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly Button _capsColor = new() { Width = 90, Height = 26, FlatStyle = FlatStyle.Flat, Margin = new(3) };
    private readonly ListBox _rules = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly CheckBox _blankDisplay = new() { AutoSize = true, Text = S.BlankOnDisplayOff };
    private readonly CheckBox _blankSleep = new() { AutoSize = true, Text = S.BlankOnSleep };
    private readonly Label _appLabel = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(12, 0, 0, 0), ForeColor = SystemColors.GrayText };
    private readonly CheckBox _advanced = new() { AutoSize = true, Anchor = AnchorStyles.Right, Margin = new(0, 0, 12, 0) };
    private readonly NumericUpDown _quickSwitch = new() { Minimum = 0, Maximum = 2000, Increment = 50, Width = 70 };
    private readonly FlowLayoutPanel _quickRow = new() { AutoSize = true, WrapContents = false };
    private HintsPage? _hintsPage;
    private readonly ComboBox _uiLanguage = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };

    /// <summary>Set when the window closed to restart the utility (e.g. after a language change).</summary>
    public bool RestartRequested { get; private set; }
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Padding = new(12, 4) };
    private readonly ListBox _templates = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _templateInfo = new() { AutoSize = true, MaximumSize = new(520, 0) };
    private nint _displayNotify;
    private readonly NumericUpDown _flashMs = new() { Minimum = LanguageStyle.MinFlashMs, Maximum = LanguageStyle.MaxFlashMs, Increment = 50, Width = 70 };
    private readonly RadioButton[] _previewButtons;
    private readonly CheckBox _autostart = new() { AutoSize = true, Text = S.StartWithWindows };
    private readonly CheckBox _startMinimized = new() { AutoSize = true, Text = S.StartMinimized };
    private readonly CheckBox _closeToTray = new() { AutoSize = true, Text = S.CloseToTray };
    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly ToolStripMenuItem _trayPause = new();
    private readonly ToolStripMenuItem _trayProfiles = new();
    private readonly ToolTip _tips = new();
    private readonly Label _check = new() { AutoSize = true, MaximumSize = new(320, 0) };
    private readonly Button _cleanAll = new() { AutoSize = true, Text = S.CleanAll };
    private Button? _reset;
    private readonly Label _scopeHint = new() { AutoSize = true, MaximumSize = new(320, 0), ForeColor = SystemColors.GrayText };
    private readonly Button _scopeReset = new() { AutoSize = true };
    private readonly GroupBox _groupsBox = new() { Text = S.GroupColors, Width = 345, AutoSize = true, Padding = new(8) };
    private readonly Button _resetKeys = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(4, 1, 4, 1) };
    private nint _trayIconHandle;

    public MainForm(ProfileStore store, IHidProvider hid, bool live, bool startMinimized)
    {
        _live = live;
        _allowShow = !startMinimized;
        Text = S.AppName;
        Font = new Font("Segoe UI", 9.5f);
        AutoScaleMode = AutoScaleMode.Dpi;
        MinimumSize = new Size(1150, 700);
        Size = new Size(1360, 820);
        StartPosition = FormStartPosition.CenterScreen;
        try
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath);
        }
        catch (Exception e) when (e is ArgumentException or IOException)
        {
        }

        _previewButtons =
        [
            ScopeTab(S.Common, null),
            ScopeTab("EN", Lang.En),
            ScopeTab("RU", Lang.Ru),
            ScopeTab("UA", Lang.Ua),
        ];

        _ = Handle; // events may arrive before the window is shown
        _app = new Controller(this, store, hid, live);
        BuildLayout();
        BuildTray();
        Wire();
        LoadProfileIntoControls();
        RefreshProfiles();
        OnStatus(_app.Engine.Status);
        RefreshLanguage();
        _app.Start();
    }

    // ---- layout ----------------------------------------------------------

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new(8) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Status bar
        var top = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _statusDot.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using var b = new SolidBrush(_statusDot.ForeColor);
            e.Graphics.FillEllipse(b, 1, 1, _statusDot.Width - 3, _statusDot.Height - 3);
        };
        top.Controls.Add(_statusDot, 0, 0);
        top.Controls.Add(_status, 1, 0);
        top.Controls.Add(_language, 2, 0);
        top.Controls.Add(_appLabel, 3, 0);
        top.Controls.Add(_advanced, 4, 0);
        top.Controls.Add(_pause, 5, 0);
        root.Controls.Add(top, 0, 0);

        var editor = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        editor.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 380));
        editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        editor.Controls.Add(BuildLeft(), 0, 0);
        editor.Controls.Add(BuildCenter(), 1, 0);
        editor.Controls.Add(BuildRight(), 2, 0);
        var lighting = new TabPage(S.TabLighting) { Padding = new(4) };
        lighting.Controls.Add(editor);
        var programs = new TabPage(S.TabPrograms) { Padding = new(8) };
        programs.Controls.Add(BuildPrograms());
        _hintsPage = new HintsPage(_app, (initial, title) => PickColor(initial, title, out Rgb c) ? c : null, PaintSwatch, _tips);
        var hints = new TabPage(S.TabHints) { Padding = new(4) };
        hints.Controls.Add(_hintsPage);
        _tabs.TabPages.Add(lighting);
        _tabs.TabPages.Add(hints);
        _tabs.TabPages.Add(programs);
        root.Controls.Add(_tabs, 0, 1);

        var hint = new Label { Text = S.OnboardHint, AutoSize = true, ForeColor = SystemColors.GrayText, Padding = new(0, 6, 0, 0) };
        root.Controls.Add(hint, 0, 2);
        Controls.Add(root);
    }

    private TableLayoutPanel BuildLeft()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1 };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var profiles = new GroupBox { Text = S.Profiles, Dock = DockStyle.Fill, Padding = new(8) };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new(0, 6, 0, 0) };
        buttons.Controls.Add(Btn(S.NewProfile, (_, _) => NewProfile()));
        buttons.Controls.Add(Btn(S.Copy, (_, _) => CopyProfile()));
        buttons.Controls.Add(Btn(S.Rename, (_, _) => RenameProfile()));
        buttons.Controls.Add(Btn(S.Delete, (_, _) => DeleteProfile()));
        buttons.Controls.Add(Btn(S.Import, (_, _) => ImportProfile()));
        buttons.Controls.Add(Btn(S.Export, (_, _) => ExportProfile()));
        _reset = Btn(S.Reset, (_, _) => ResetProfile());
        buttons.Controls.Add(_reset);
        profiles.Controls.Add(_profiles);
        profiles.Controls.Add(buttons);
        panel.Controls.Add(profiles, 0, 0);

        var settings = new GroupBox { Text = S.Settings, Dock = DockStyle.Top, AutoSize = true, Padding = new(8) };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        flow.Controls.AddRange([_autostart, _startMinimized, _closeToTray, _blankDisplay, _blankSleep]);
        var langRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 4, 0, 0) };
        langRow.Controls.Add(new Label { Text = S.UiLanguage, AutoSize = true, Padding = new(0, 5, 4, 0) });
        foreach (var (_, name) in AppSettings.UiLanguages) _uiLanguage.Items.Add(name);
        langRow.Controls.Add(_uiLanguage);
        _tips.SetToolTip(_uiLanguage, S.UiLanguageTip);
        flow.Controls.Add(langRow);
        settings.Controls.Add(flow);

        panel.Controls.Add(settings, 0, 1);
        return panel;
    }

    private Font? _tabFont, _tabFontBold;

    private static RadioButton ScopeTab(string text, Lang? lang)
    {
        var tab = new RadioButton
        {
            Text = text, Tag = lang, Checked = lang is null, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat,
            TextAlign = ContentAlignment.MiddleCenter, Size = new(lang is null ? 110 : 70, 30), Margin = new(2, 0, 2, 0),
        };
        tab.FlatAppearance.BorderSize = 1;
        return tab;
    }

    /// <summary>Paints the scope tabs: a language tab carries its colour, the chosen tab is framed.</summary>
    private void PaintTabs()
    {
        foreach (RadioButton tab in _previewButtons)
        {
            Rgb c = tab.Tag is Lang l ? _app.Active.Language.Colors.GetValueOrDefault(l) : new Rgb(0xF0, 0xF0, 0xF0);
            tab.BackColor = Color.FromArgb(c.R, c.G, c.B);
            tab.ForeColor = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 140 ? Color.Black : Color.White;
            _tabFont ??= new Font(Font, FontStyle.Regular);
            _tabFontBold ??= new Font(Font, FontStyle.Bold);
            tab.Font = tab.Checked ? _tabFontBold : _tabFont;
            tab.FlatAppearance.BorderColor = tab.Checked ? Color.Black : Color.Silver;
            tab.FlatAppearance.BorderSize = tab.Checked ? 3 : 1;
            tab.FlatAppearance.CheckedBackColor = tab.BackColor;
        }
    }

    /// <summary>The "Games and programs" tab: game templates and profiles bound to programs.</summary>
    private TableLayoutPanel BuildPrograms()
    {
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        var games = new GroupBox { Text = S.GameTemplates, Dock = DockStyle.Fill, Padding = new(10) };
        var gamesFlow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        gamesFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        gamesFlow.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
        gamesFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        gamesFlow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        gamesFlow.Controls.Add(new Label { Text = S.GameTemplatesHint, AutoSize = true, MaximumSize = new(520, 0), ForeColor = SystemColors.GrayText, Padding = new(0, 0, 0, 6) });
        foreach (GameTemplate t in GameTemplates.All) _templates.Items.Add(new TemplateItem(t));
        _templates.SelectedIndexChanged += (_, _) => RefreshTemplate();
        gamesFlow.Controls.Add(_templates);
        var gameButtons = new FlowLayoutPanel { AutoSize = true, Padding = new(0, 6, 0, 6) };
        gameButtons.Controls.Add(Btn(S.CreateProfile, (_, _) => CreateFromTemplate(bind: false)));
        gameButtons.Controls.Add(Btn(S.CreateAndBind, (_, _) => CreateFromTemplate(bind: true)));
        gamesFlow.Controls.Add(gameButtons);
        gamesFlow.Controls.Add(_templateInfo);
        games.Controls.Add(gamesFlow);
        page.Controls.Add(games, 0, 0);

        var apps = new GroupBox { Text = S.AppProfiles, Dock = DockStyle.Fill, Padding = new(10) };
        var appsFlow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        appsFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        appsFlow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        appsFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        appsFlow.Controls.Add(new Label { Text = S.AppRuleHint, AutoSize = true, MaximumSize = new(520, 0), ForeColor = SystemColors.GrayText, Padding = new(0, 0, 0, 6) });
        appsFlow.Controls.Add(_rules);
        var appButtons = new FlowLayoutPanel { AutoSize = true, Padding = new(0, 6, 0, 0) };
        appButtons.Controls.Add(Btn(S.AddRule, (_, _) => AddRule()));
        appButtons.Controls.Add(Btn(S.RemoveRule, (_, _) => RemoveRule()));
        appsFlow.Controls.Add(appButtons);
        apps.Controls.Add(appsFlow);
        page.Controls.Add(apps, 1, 0);
        _templates.SelectedIndex = 0;
        return page;
    }

    private sealed record TemplateItem(GameTemplate Template)
    {
        public override string ToString() => Template.Name;
    }

    private void RefreshTemplate()
    {
        if (_templates.SelectedItem is not TemplateItem item) return;
        GameTemplate t = item.Template;
        string programs = t.Programs.Count == 0 ? S.TemplateAnyProgram : string.Join(", ", t.Programs);
        _templateInfo.Text = $"{S.TemplateInfo.GetValueOrDefault(t.Id, "")}\n\n{S.TemplatePrograms} {programs}";
    }

    private void CreateFromTemplate(bool bind)
    {
        if (_templates.SelectedItem is not TemplateItem item) return;
        GameTemplate t = item.Template;
        Profile p = t.Build(t.Id == "wasd" ? S.GameName : t.Name);
        _app.Add(p);
        RefreshProfiles();
        if (bind)
        {
            AddRule(t.Programs.Count > 0 ? t.Programs[0] : null);
            return;
        }
        _tabs.SelectedIndex = 0;
    }

    private TableLayoutPanel BuildCenter()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new(6, 0, 6, 0) };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var preview = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, WrapContents = false };
        preview.Controls.Add(new Label { Text = S.Preview, AutoSize = true, Padding = new(0, 7, 4, 0) });
        preview.Controls.AddRange(_previewButtons);
        panel.Controls.Add(preview, 0, 0);
        panel.Controls.Add(_keyboard, 0, 1);
        return panel;
    }

    private FlowLayoutPanel BuildRight()
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };

        // Per-language settings, shown on a language tab.
        var perLang = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        var colorRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        colorRow.Controls.Add(new Label { Text = S.LanguageColor, AutoSize = true, Padding = new(0, 7, 4, 0) });
        _langColor.FlatAppearance.BorderColor = Color.Gray;
        _langColor.Click += (_, _) =>
        {
            if (_preview is Lang l) PickLanguageColor(l);
        };
        colorRow.Controls.Add(_langColor);
        perLang.Controls.Add(colorRow);
        perLang.Controls.Add(_langHint);
        _lettersAsLang.CheckedChanged += (_, _) => LettersAsLanguage();
        perLang.Controls.Add(_lettersAsLang);
        _langPreview.Click += (_, _) =>
        {
            if (_preview is Lang l) _app.PreviewSwitch(l);
        };
        perLang.Controls.Add(_langPreview);
        _langBox.Controls.Add(perLang);
        flow.Controls.Add(_langBox);

        var lang = _indicationBox;
        var langFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        langFlow.Controls.Add(_extend);
        var indicatorRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        indicatorRow.Controls.Add(_indicator);
        indicatorRow.Controls.Add(_indicatorKey);
        langFlow.Controls.Add(indicatorRow);
        langFlow.Controls.Add(_flash);
        foreach (string name in S.EffectNames) _effect.Items.Add(name);
        langFlow.Controls.Add(_effect);
        var flashRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        flashRow.Controls.Add(_flashMs);
        flashRow.Controls.Add(new Label { Text = S.FlashMs, AutoSize = true, Padding = new(0, 5, 8, 0) });
        flashRow.Controls.Add(Btn(S.TestFlash, (_, _) => _app.Update(flash: true)));
        langFlow.Controls.Add(flashRow);
        _quickRow.Controls.Add(_quickSwitch);
        _quickRow.Controls.Add(new Label { Text = S.QuickSwitch, AutoSize = true, Padding = new(0, 5, 0, 0) });
        _tips.SetToolTip(_quickSwitch, S.QuickSwitchTip);
        langFlow.Controls.Add(_quickRow);
        foreach (string name in S.CapsNames) _caps.Items.Add(name);
        var capsRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        capsRow.Controls.Add(new Label { Text = S.CapsLabel, AutoSize = true, Padding = new(0, 7, 4, 0) });
        capsRow.Controls.Add(_caps);
        _capsColor.FlatAppearance.BorderColor = Color.Gray;
        _capsColor.Click += (_, _) => PickCapsColor();
        capsRow.Controls.Add(_capsColor);
        langFlow.Controls.Add(capsRow);
        lang.Controls.Add(langFlow);
        flow.Controls.Add(lang);

        var check = new GroupBox { Text = S.ColorCheck, Width = 345, AutoSize = true, Padding = new(8) };
        var checkFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        _cleanAll.Click += (_, _) =>
        {
            if (ColorQuality.CleanProfile(_app.Active) > 0) _app.Edited();
        };
        checkFlow.Controls.Add(_check);
        checkFlow.Controls.Add(_cleanAll);
        check.Controls.Add(checkFlow);
        flow.Controls.Add(check);

        var groups = _groupsBox;
        var groupsFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        _scopeReset.Click += (_, _) => ResetScope();
        groupsFlow.Controls.Add(_scopeHint);
        groupsFlow.Controls.Add(_scopeReset);
        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (KeyGroup group in Enum.GetValues<KeyGroup>())
        {
            KeyGroup g = group;
            var swatch = Swatch((_, _) => PickGroupColor(g));
            swatch.Width = 132;
            var menu = new ContextMenuStrip();
            menu.Items.Add(S.AsCommon, null, (_, _) => ClearGroup(g));
            menu.Opening += (_, e) => e.Cancel = _preview is not Lang l || !_app.Active.HasGroupOverride(g, l);
            swatch.ContextMenuStrip = menu;
            _groupButtons[group] = swatch;
            var link = new LinkLabel { Text = S.Group(group), AutoSize = true, Padding = new(0, 6, 0, 0) };
            link.LinkClicked += (_, _) => _keyboard.Select(KeysOf(g));
            _tips.SetToolTip(link, S.SelectAll);
            grid.Controls.Add(swatch);
            grid.Controls.Add(link);
        }
        groupsFlow.Controls.Add(grid);
        groups.Controls.Add(groupsFlow);
        flow.Controls.Add(groups);

        var keys = new GroupBox { Text = S.SelectedKeys, Width = 345, AutoSize = true, Padding = new(8) };
        var keysFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown };
        var keyButtons = new FlowLayoutPanel { AutoSize = true };
        keyButtons.Controls.Add(Btn(S.SetColor, (_, _) => PickKeyColor()));
        _resetKeys.Click += (_, _) => ResetKeys();
        keyButtons.Controls.Add(_resetKeys);
        keysFlow.Controls.Add(_selected);
        keysFlow.Controls.Add(keyButtons);
        keys.Controls.Add(keysFlow);
        flow.Controls.Add(keys);

        var bright = _brightBox;
        _brightnessValue.Dock = DockStyle.Top;
        bright.Controls.Add(_brightness);
        bright.Controls.Add(_brightnessValue);
        flow.Controls.Add(bright);


        foreach (Key key in KeyMap.Keys) _indicatorKey.Items.Add(new KeyItem(key));
        return flow;
    }

    private static Button Btn(string text, EventHandler click)
    {
        var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(4, 1, 4, 1) };
        b.Click += click;
        return b;
    }

    private static Button Swatch(EventHandler click)
    {
        var b = new Button { Width = 100, Height = 26, FlatStyle = FlatStyle.Flat, Margin = new(3) };
        b.FlatAppearance.BorderColor = Color.Gray;
        b.Click += click;
        return b;
    }

    private void PaintSwatch(Button b, Rgb c)
    {
        b.BackColor = Color.FromArgb(c.R, c.G, c.B);
        b.ForeColor = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 140 ? Color.Black : Color.White;
        bool poor = ColorQuality.Rate(c) == ColorRating.Poor;
        b.Text = poor ? "⚠ " + c.ToHex() : c.ToHex();
        _tips.SetToolTip(b, ColorPicker.Describe(c).Text);
    }

    private void RefreshCheck()
    {
        Profile p = _app.Active;
        IReadOnlyList<Rgb> poor = ColorQuality.PoorColors(p);
        IReadOnlyList<Lang> hidden = ColorQuality.HiddenFlashes(p);
        var lines = new List<string>();
        if (poor.Count > 0)
            lines.Add(string.Format(CultureInfo.CurrentCulture, S.CheckPoor, string.Join(", ", poor.Take(6).Select(c => c.ToHex()))));
        if (hidden.Count > 0 && p.Language.FlashEnabled)
            lines.Add(string.Format(CultureInfo.CurrentCulture, S.CheckHidden, string.Join(", ", hidden.Select(Languages.Code))));
        if (ColorQuality.HiddenCaps(p)) lines.Add(S.CheckCaps);
        _check.Text = lines.Count == 0 ? S.CheckOk : string.Join(Environment.NewLine, lines);
        _check.ForeColor = lines.Count == 0 ? Color.FromArgb(0, 130, 60) : Color.FromArgb(190, 40, 30);
        _cleanAll.Visible = poor.Any(ColorQuality.HasFaintTint);
        if (_reset is not null) _reset.Enabled = Profile.BuiltIn(p.Id) is not null;
    }

    private void ResetProfile()
    {
        if (MessageBox.Show(this, string.Format(CultureInfo.CurrentCulture, S.ResetConfirm, _app.Active.Name), S.AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _app.ResetBuiltIn();
        RefreshProfiles();
    }

    private sealed record KeyItem(Key Key)
    {
        public override string ToString() => $"{KeyboardView.CapLabel(Key)}  ({Key.Name})";
    }

    // ---- wiring ----------------------------------------------------------

    private void Wire()
    {
        _app.StatusChanged += OnStatus;
        _app.LanguageChanged += RefreshLanguage;
        _app.ProfileChanged += () =>
        {
            LoadProfileIntoControls();
            RefreshKeyboard();
        };
        _advanced.Text = S.Advanced;
        _tips.SetToolTip(_advanced, S.AdvancedTip);
        _advanced.Checked = _app.Settings.AdvancedMode;
        _advanced.CheckedChanged += (_, _) =>
        {
            _app.Settings.AdvancedMode = _advanced.Checked;
            _app.SettingsEdited();
            ApplyAdvanced();
        };
        _uiLanguage.SelectedIndex = Math.Max(0, AppSettings.UiLanguages.ToList().FindIndex(l => l.Code == S.Code));
        _uiLanguage.SelectedIndexChanged += (_, _) => ChangeUiLanguage();
        _quickSwitch.Value = Math.Clamp(_app.Settings.QuickSwitchMs, 0, 2000);
        _quickSwitch.ValueChanged += (_, _) =>
        {
            _app.Settings.QuickSwitchMs = (int)_quickSwitch.Value;
            _app.SettingsEdited();
        };
        ApplyAdvanced();
        _app.Warning += message => _tray.ShowBalloonTip(5000, S.AppName, message, ToolTipIcon.Warning);
        _keyboard.SelectionChanged += (_, _) => RefreshSelection();
        _profiles.SelectedIndexChanged += (_, _) =>
        {
            if (_updating || _profiles.SelectedItem is not Profile p || p == _app.Active) return;
            _app.Activate(p);
            RefreshTrayProfiles();
        };
        _profiles.DoubleClick += (_, _) => RenameProfile();
        _pause.Click += (_, _) => TogglePause();
        _brightness.ValueChanged += (_, _) =>
        {
            _brightnessValue.Text = $"{Math.Round(_brightness.Value * 100.0 / 255)}%";
            if (_updating) return;
            _app.Active.Brightness = (byte)_brightness.Value;
            _app.Edited();
        };
        _extend.CheckedChanged += (_, _) => EditLanguage(s => s.ExtendLetters = _extend.Checked);
        _indicator.CheckedChanged += (_, _) => EditLanguage(s => s.IndicatorEnabled = _indicator.Checked);
        _indicatorKey.SelectedIndexChanged += (_, _) =>
        {
            if (_indicatorKey.SelectedItem is KeyItem item) EditLanguage(s => s.IndicatorKey = item.Key.Id);
        };
        _flash.CheckedChanged += (_, _) => EditLanguage(s => s.FlashEnabled = _flash.Checked);
        _flashMs.ValueChanged += (_, _) => EditLanguage(s => s.FlashMs = (int)_flashMs.Value);
        _effect.SelectedIndexChanged += (_, _) =>
        {
            if (_effect.SelectedIndex >= 0) EditLanguage(s => s.Effect = (LanguageEffect)_effect.SelectedIndex);
        };
        _caps.SelectedIndexChanged += (_, _) =>
        {
            if (_caps.SelectedIndex >= 0) EditLanguage(s => s.Caps = (CapsIndication)_caps.SelectedIndex);
        };
        _tips.SetToolTip(_extend, S.ExtendLettersTip);
        _tips.SetToolTip(_blankDisplay, S.BlankOnDisplayOffTip);
        _tips.SetToolTip(_blankSleep, S.BlankOnSleepTip);
        _blankDisplay.Checked = _app.Settings.BlankOnDisplayOff;
        _blankSleep.Checked = _app.Settings.BlankOnSleep;
        _blankDisplay.CheckedChanged += (_, _) =>
        {
            _app.Settings.BlankOnDisplayOff = _blankDisplay.Checked;
            _app.BlankSettingsChanged();
        };
        _blankSleep.CheckedChanged += (_, _) =>
        {
            _app.Settings.BlankOnSleep = _blankSleep.Checked;
            _app.BlankSettingsChanged();
        };
        _app.ShownChanged += RefreshAppLabel;
        foreach (RadioButton r in _previewButtons)
            r.CheckedChanged += (_, _) =>
            {
                if (!r.Checked) return;
                _preview = r.Tag as Lang?;
                LoadProfileIntoControls();
            };
        if (_live)
        {
            string exe = Environment.ProcessPath ?? Application.ExecutablePath;
            _autostart.Checked = Autostart.IsEnabled(exe);
            _autostart.CheckedChanged += (_, _) =>
            {
                try
                {
                    Autostart.Set(exe, _autostart.Checked);
                }
                catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                {
                    MessageBox.Show(this, e.Message, S.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
        }
        _startMinimized.Checked = _app.Settings.StartMinimized;
        _closeToTray.Checked = _app.Settings.CloseToTray;
        _startMinimized.CheckedChanged += (_, _) =>
        {
            _app.Settings.StartMinimized = _startMinimized.Checked;
            _app.SettingsEdited();
        };
        _closeToTray.CheckedChanged += (_, _) =>
        {
            _app.Settings.CloseToTray = _closeToTray.Checked;
            _app.SettingsEdited();
        };
    }

    private void EditLanguage(Action<LanguageStyle> edit)
    {
        if (_updating) return;
        edit(_app.Active.Language);
        _app.Edited();
    }

    private static IEnumerable<string> KeysOf(KeyGroup group) =>
        KeyMap.Keys.Where(k => k.Group == group).Select(k => k.Id);

    // ---- refresh ---------------------------------------------------------

    private void LoadProfileIntoControls()
    {
        _updating = true;
        try
        {
            Profile p = _app.Active;
            foreach (var (group, button) in _groupButtons)
            {
                PaintSwatch(button, p.GroupColor(group, _preview));
                if (_preview is Lang l && p.HasGroupOverride(group, l)) button.Text += " · " + Languages.Code(l);
            }
            RefreshScope();
            if (_preview is Lang current)
            {
                Rgb langColor = p.Language.Colors.GetValueOrDefault(current);
                PaintSwatch(_langColor, langColor);
                _lettersAsLang.Checked = p.HasGroupOverride(KeyGroup.Letters, current) &&
                    p.GroupColor(KeyGroup.Letters, current) == langColor;
            }
            PaintTabs();
            _brightness.Value = p.Brightness;
            _brightnessValue.Text = $"{Math.Round(p.Brightness * 100.0 / 255)}%";
            _extend.Checked = p.Language.ExtendLetters;
            _indicator.Checked = p.Language.IndicatorEnabled;
            _indicatorKey.SelectedItem = _indicatorKey.Items.Cast<KeyItem>().FirstOrDefault(i => i.Key.Id == p.Language.IndicatorKey);
            _flash.Checked = p.Language.FlashEnabled;
            _effect.SelectedIndex = (int)p.Language.Effect;
            _effect.Enabled = p.Language.FlashEnabled;
            _caps.SelectedIndex = (int)p.Language.Caps;
            PaintSwatch(_capsColor, p.Language.CapsColor);
            _capsColor.Enabled = p.Language.Caps != CapsIndication.Off;
            _flashMs.Value = Math.Clamp(p.Language.FlashMs, LanguageStyle.MinFlashMs, LanguageStyle.MaxFlashMs);
        }
        finally
        {
            _updating = false;
        }
        RefreshKeyboard();
        RefreshSelection();
        RefreshLanguage();
        RefreshCheck();
    }

    private void RefreshProfiles()
    {
        _updating = true;
        try
        {
            _profiles.BeginUpdate();
            _profiles.Items.Clear();
            foreach (Profile p in _app.Profiles) _profiles.Items.Add(p);
            _profiles.SelectedItem = _app.Active;
            _profiles.DisplayMember = nameof(Profile.Name);
            _profiles.EndUpdate();
            RefreshRules();
        }
        finally
        {
            _updating = false;
        }
        RefreshTrayProfiles();
    }

    private void RefreshKeyboard()
    {
        Lang lang = _preview ?? _app.Language;
        _keyboard.Show(_app.Frame(lang), _app.Letters(lang));
    }

    private void RefreshSelection()
    {
        int n = _keyboard.Selection.Count;
        _selected.Text = n == 0 ? S.SelectedNone : string.Format(CultureInfo.CurrentCulture, S.Selected, n);
    }

    private void RefreshRules()
    {
        _rules.BeginUpdate();
        _rules.Items.Clear();
        foreach (AppRule r in _app.Settings.AppRules)
        {
            string name = _app.Profiles.FirstOrDefault(p => p.Id == r.ProfileId)?.Name ?? "?";
            _rules.Items.Add(new RuleItem(r, $"{r.Exe} → {name}"));
        }
        _rules.EndUpdate();
    }

    private sealed record RuleItem(AppRule Rule, string Text)
    {
        public override string ToString() => Text;
    }

    private void AddRule(string? exe = null)
    {
        using var dialog = new AppRuleDialog(_app.RecentApps, _app.Profiles, _app.Active, exe);
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.Rule is not AppRule rule) return;
        _app.Settings.AppRules.RemoveAll(r => string.Equals(r.Exe, rule.Exe, StringComparison.OrdinalIgnoreCase));
        _app.Settings.AppRules.Add(rule);
        _app.SettingsEdited();
        RefreshRules();
        _app.ApplyAppRule();
    }

    private void RemoveRule()
    {
        if (_rules.SelectedItem is not RuleItem item) return;
        _app.Settings.AppRules.Remove(item.Rule);
        _app.SettingsEdited();
        RefreshRules();
        _app.ApplyAppRule();
    }

    private void RefreshAppLabel()
    {
        _appLabel.Text = _app.AppProfileFor is string app
            ? string.Format(CultureInfo.CurrentCulture, S.ShownByApp, _app.Shown.Name, app) : "";
        RefreshLanguage();
    }

    private void PickCapsColor()
    {
        if (!PickColor(_app.Active.Language.CapsColor, string.Format(CultureInfo.CurrentCulture, S.ColorFor, "Caps Lock"), out Rgb c)) return;
        _app.Active.Language.CapsColor = c;
        _app.Edited();
    }

    private void RefreshLanguage()
    {
        Lang lang = _app.Language;
        Rgb c = _app.Shown.Language.Colors.GetValueOrDefault(lang);
        _language.Text = $"{S.Language}: {Languages.Code(lang)}";
        _language.BackColor = Color.FromArgb(c.R, c.G, c.B);
        _language.ForeColor = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 140 ? Color.Black : Color.White;
        if (_preview is null) RefreshKeyboard();
        UpdateTrayIcon();
    }

    private void OnStatus(EngineStatus status)
    {
        (string text, Color dot) = status.State switch
        {
            EngineState.Connected => (string.Format(CultureInfo.CurrentCulture, S.Connected,
                $"{status.Device?.Product} {status.Device?.Firmware}".Trim()), Color.FromArgb(0, 190, 90)),
            EngineState.Paused => (S.Paused, Color.Goldenrod),
            EngineState.KeyboardTookOver => (S.TookOver, Color.Goldenrod),
            EngineState.Error => (string.Format(CultureInfo.CurrentCulture, S.Error, status.Detail), Color.IndianRed),
            _ => (S.Searching, Color.Gray),
        };
        _status.Text = text;
        _statusDot.ForeColor = dot;
        _statusDot.Invalidate();
        bool paused = status.State is EngineState.Paused or EngineState.KeyboardTookOver;
        _pause.Text = paused ? S.Resume : S.Pause;
        _trayPause.Text = _pause.Text;
        _tray.Text = Truncate($"{S.AppName}: {text}", 63);
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    private void TogglePause()
    {
        if (_app.Engine.Paused)
        {
            _app.Engine.Resume();
            _app.Update(flash: false);
        }
        else _app.Engine.Pause();
    }

    // ---- editing ---------------------------------------------------------

    private bool PickColor(Rgb initial, string title, out Rgb color)
    {
        using var picker = new ColorPicker(title, initial);
        color = initial;
        if (picker.ShowDialog(this) != DialogResult.OK) return false;
        color = picker.Color;
        return true;
    }

    private string ScopeName => _preview is Lang l ? Languages.Code(l) : S.AllLanguages;

    private void RefreshScope()
    {
        Profile p = _app.Active;
        if (_preview is Lang l)
        {
            string code = Languages.Code(l);
            _groupsBox.Text = $"{S.GroupColors} — {code}";
            _scopeHint.Text = string.Format(CultureInfo.CurrentCulture, S.ScopeHint, code);
            _scopeHint.Visible = true;
            _scopeReset.Text = string.Format(CultureInfo.CurrentCulture, S.ScopeReset, code);
            _scopeReset.Visible = p.HasOverrides(l);
            _resetKeys.Text = S.AsCommon;
            _langBox.Text = string.Format(CultureInfo.CurrentCulture, S.LanguageTab, code);
            _langHint.Text = string.Format(CultureInfo.CurrentCulture, S.LanguageColorHint, code, KeyboardView.CapLabel(KeyMap.TryGet(p.Language.IndicatorKey, out Key k) ? k : KeyMap.Get("Escape")));
            _lettersAsLang.Text = string.Format(CultureInfo.CurrentCulture, S.LettersAsLanguage, code);
            _langPreview.Text = string.Format(CultureInfo.CurrentCulture, S.PreviewSwitch, code);
        }
        else
        {
            _groupsBox.Text = S.GroupColors;
            _scopeHint.Visible = _scopeReset.Visible = false;
            _resetKeys.Text = S.ResetToGroup;
        }
        bool common = _preview is null;
        _langBox.Visible = !common;
        _indicationBox.Visible = common;
        _brightBox.Visible = common;
    }

    private void ResetScope()
    {
        if (_preview is not Lang l) return;
        if (MessageBox.Show(this, string.Format(CultureInfo.CurrentCulture, S.ScopeResetConfirm, Languages.Code(l)), S.AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _app.Active.ClearLanguage(l);
        _app.Edited();
    }

    private void ClearGroup(KeyGroup group)
    {
        if (_preview is not Lang l) return;
        _app.Active.ClearGroup(group, l);
        _app.Edited();
    }

    private void PickGroupColor(KeyGroup group)
    {
        string title = $"{string.Format(CultureInfo.CurrentCulture, S.ColorFor, S.Group(group))} — {ScopeName}";
        if (!PickColor(_app.Active.GroupColor(group, _preview), title, out Rgb c)) return;
        _app.Active.SetGroup(group, c, _preview);
        _app.Edited();
    }

    private void PickLanguageColor(Lang lang)
    {
        if (!PickColor(_app.Active.Language.Colors.GetValueOrDefault(lang), string.Format(CultureInfo.CurrentCulture, S.ColorFor, Languages.Code(lang)), out Rgb c)) return;
        bool linked = _app.Active.HasGroupOverride(KeyGroup.Letters, lang) &&
            _app.Active.GroupColor(KeyGroup.Letters, lang) == _app.Active.Language.Colors.GetValueOrDefault(lang);
        _app.Active.Language.Colors[lang] = c;
        if (linked) _app.Active.SetGroup(KeyGroup.Letters, c, lang);
        _app.Edited();
    }

    /// <summary>"Letters in the language colour": the language's Letters colour follows its language colour.</summary>
    private void LettersAsLanguage()
    {
        if (_updating || _preview is not Lang lang) return;
        if (_lettersAsLang.Checked) _app.Active.SetGroup(KeyGroup.Letters, _app.Active.Language.Colors.GetValueOrDefault(lang), lang);
        else _app.Active.ClearGroup(KeyGroup.Letters, lang);
        _app.Edited();
    }

    private void PickKeyColor()
    {
        if (_keyboard.Selection.Count == 0) return;
        Key first = KeyMap.Get(_keyboard.Selection.First());
        Rgb current = _app.Frame(_preview ?? _app.Language)[first.Led];
        string title = $"{string.Format(CultureInfo.CurrentCulture, S.Selected, _keyboard.Selection.Count)} — {ScopeName}";
        if (!PickColor(current, title, out Rgb c)) return;
        foreach (string id in _keyboard.Selection) _app.Active.SetKey(id, c, _preview);
        _app.Edited();
    }

    private void ResetKeys()
    {
        foreach (string id in _keyboard.Selection) _app.Active.ClearKey(id, _preview);
        _app.Edited();
    }

    private void NewProfile()
    {
        var p = new Profile { Name = S.NewProfileName };
        _app.Add(p);
        RefreshProfiles();
    }

    private void CopyProfile()
    {
        Profile p = _app.Active.Clone(newId: true);
        p.Name += S.CopySuffix;
        _app.Add(p);
        RefreshProfiles();
    }

    private void RenameProfile()
    {
        string? name = Prompt.Show(this, S.RenamePrompt, _app.Active.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        _app.Active.Name = name.Trim().Length > 60 ? name.Trim()[..60] : name.Trim();
        _app.Edited();
        RefreshProfiles();
    }

    private void DeleteProfile()
    {
        if (_app.Profiles.Count <= 1)
        {
            MessageBox.Show(this, S.LastProfile, S.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this, string.Format(CultureInfo.CurrentCulture, S.DeleteConfirm, _app.Active.Name), S.AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _app.Remove(_app.Active);
        RefreshProfiles();
    }

    private void ImportProfile()
    {
        using var dialog = new OpenFileDialog { Filter = "JSON (*.json)|*.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            Profile p = ProfileStore.ReadProfile(dialog.FileName);
            p.Id = Guid.NewGuid().ToString("N");
            _app.Add(p);
            RefreshProfiles();
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, string.Format(CultureInfo.CurrentCulture, S.ImportFailed, e.Message), S.AppName,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ExportProfile()
    {
        using var dialog = new SaveFileDialog { Filter = "JSON (*.json)|*.json", FileName = _app.Active.Name + ".json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            ProfileStore.Export(_app.Active, dialog.FileName);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, string.Format(CultureInfo.CurrentCulture, S.SaveFailed, e.Message), S.AppName,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ---- tray ------------------------------------------------------------

    private void BuildTray()
    {
        _trayMenu.Items.Add(S.Open, null, (_, _) => ShowWindow());
        _trayProfiles.Text = S.Profiles;
        _trayMenu.Items.Add(_trayProfiles);
        _trayPause.Click += (_, _) => TogglePause();
        _trayMenu.Items.Add(_trayPause);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(S.Exit, null, (_, _) => ExitApp());
        _tray.ContextMenuStrip = _trayMenu;
        _tray.DoubleClick += (_, _) => ShowWindow();
        _tray.Visible = _live;
    }

    private void RefreshTrayProfiles()
    {
        _trayProfiles.DropDownItems.Clear();
        foreach (Profile p in _app.Profiles)
        {
            Profile profile = p;
            var item = new ToolStripMenuItem(p.Name) { Checked = p == _app.Active };
            item.Click += (_, _) =>
            {
                _app.Activate(profile);
                RefreshProfiles();
            };
            _trayProfiles.DropDownItems.Add(item);
        }
    }

    private void UpdateTrayIcon()
    {
        Lang lang = _app.Language;
        Rgb c = _app.Active.Language.Colors.GetValueOrDefault(lang);
        using var bitmap = new Bitmap(32, 32);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using var fill = new SolidBrush(Color.FromArgb(c.R, c.G, c.B));
            g.FillEllipse(fill, 0, 0, 31, 31);
            using var font = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(0.299 * c.R + 0.587 * c.G + 0.114 * c.B > 140 ? Color.Black : Color.White);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(Languages.Code(lang), font, ink, new RectangleF(0, 0, 32, 32), format);
        }
        nint handle = bitmap.GetHicon();
        Icon icon = System.Drawing.Icon.FromHandle(handle);
        Icon? old = _tray.Icon;
        _tray.Icon = icon;
        old?.Dispose();
        if (_trayIconHandle != 0) DestroyIcon(_trayIconHandle);
        _trayIconHandle = handle;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);

    private void ShowWindow()
    {
        _allowShow = true;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ChangeUiLanguage()
    {
        string code = AppSettings.UiLanguages[Math.Max(0, _uiLanguage.SelectedIndex)].Code;
        if (code == _app.Settings.UiLanguage) return;
        _app.Settings.UiLanguage = code;
        _app.SettingsEdited();
        _app.SaveNow();
        if (code == S.Code || !_live) return;
        if (MessageBox.Show(this, Strings.All.First(t => t.Code == code).RestartPrompt, S.AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        RestartRequested = true;
        ExitApp();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    private static readonly Guid DisplayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_live && _displayNotify == 0)
        {
            Guid guid = DisplayState;
            _displayNotify = RegisterPowerSettingNotification(Handle, ref guid, 0);
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_POWERBROADCAST = 0x0218, PBT_POWERSETTINGCHANGE = 0x8013;
        if (m.Msg == WM_POWERBROADCAST && (int)m.WParam == PBT_POWERSETTINGCHANGE && m.LParam != 0)
        {
            Guid setting = Marshal.PtrToStructure<Guid>(m.LParam);
            if (setting == DisplayState && _app is not null)
            {
                int state = Marshal.ReadInt32(m.LParam, 20); // POWERBROADCAST_SETTING.Data after Guid + DataLength
                _app.SetBlank(Controller.Display, state == 0);
            }
        }
        base.WndProc(ref m);
    }

    [LibraryImport("user32.dll")]
    private static partial nint RegisterPowerSettingNotification(nint recipient, ref Guid setting, int flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterPowerSettingNotification(nint handle);

    protected override void SetVisibleCore(bool value)
    {
        if (!_allowShow)
        {
            value = false;
            if (!IsHandleCreated) CreateHandle();
        }
        base.SetVisibleCore(value);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_exiting && _live && _app.Settings.CloseToTray && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!_app.Settings.TrayHintShown)
            {
                _tray.ShowBalloonTip(4000, S.AppName, S.TrayHint, ToolTipIcon.Info);
                _app.Settings.TrayHintShown = true;
                _app.SettingsEdited();
            }
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _tray.Visible = false;
        _app.Dispose(); // gives the keyboard its previous lighting back
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Dispose();
            _trayMenu.Dispose();
            _tips.Dispose();
            if (_displayNotify != 0)
            {
                UnregisterPowerSettingNotification(_displayNotify);
                _displayNotify = 0;
            }
        }
        if (_trayIconHandle != 0)
        {
            DestroyIcon(_trayIconHandle);
            _trayIconHandle = 0;
        }
        base.Dispose(disposing);
    }

    /// <summary>Snapshot aid: a profile with a white group and a faint tint, to show the colour check.</summary>
    public void DemoWarnings()
    {
        _app.Active.Groups[KeyGroup.Space] = new(0xFF, 0xFF, 0xFF);
        _app.Active.Language.Colors[Lang.Ru] = new(0xE0, 0x10, 0x10);
        _app.Active.Groups[KeyGroup.Letters] = new(0x00, 0xE0, 0x20);
        _app.Edited();
    }

    /// <summary>Snapshot aid: the Games and programs tab.</summary>
    public void ShowProgramsTab() => _tabs.SelectedIndex = 2;

    /// <summary>Snapshot aid: the Hints tab, optionally with all settings.</summary>
    public void ShowHintsTab(bool advanced)
    {
        _advanced.Checked = advanced;
        _tabs.SelectedIndex = 1;
    }

    private void ApplyAdvanced()
    {
        _quickRow.Visible = _advanced.Checked;
        _hintsPage?.SetAdvanced(_advanced.Checked);
    }

    /// <summary>Snapshot aid: RU letters in their own colour.</summary>
    public void DemoLanguageColors()
    {
        _app.Active.SetGroup(KeyGroup.Letters, new(0xFF, 0x00, 0xFF), Lang.Ru);
        _app.Active.SetKey("Space", new(0xFF, 0x00, 0xFF), Lang.Ru);
        _app.Edited();
    }

    /// <summary>Renders the window into a PNG without showing it (for documentation and checks).</summary>
    public void Snapshot(string path, Lang? preview)
    {
        if (preview is Lang lang) _previewButtons.First(b => b.Tag is Lang l && l == lang).Checked = true;
        _keyboard.Select(KeysOf(KeyGroup.Navigation));
        _allowShow = true;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        ShowInTaskbar = false;
        Show();
        Application.DoEvents();
        using var bitmap = new Bitmap(Width, Height);
        DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height));
        bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        Close();
    }
}

/// <summary>A minimal text prompt.</summary>
internal static class Prompt
{
    public static string? Show(IWin32Window owner, string label, string value)
    {
        using var form = new Form
        {
            Text = Strings.Current.AppName, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Font = new Font("Segoe UI", 9.5f), Padding = new(12),
        };
        var box = new TextBox { Text = value, Width = 320, MaxLength = 60 };
        var ok = new Button { Text = Strings.Current.Ok, DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = Strings.Current.Cancel, DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([cancel, ok]);
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label { Text = label, AutoSize = true });
        layout.Controls.Add(box);
        layout.Controls.Add(buttons);
        form.Controls.Add(layout);
        form.AcceptButton = ok;
        form.CancelButton = cancel;
        return form.ShowDialog(owner) == DialogResult.OK ? box.Text : null;
    }
}

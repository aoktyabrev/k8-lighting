// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Globalization;
using K8Lighting.Core;

namespace K8Lighting.App;

/// <summary>The Hints tab: which keys light up while a modifier is held, and how.</summary>
internal sealed class HintsPage : TableLayoutPanel
{
    private static readonly HintText T = HintText.Current;
    private static readonly Strings S = Strings.Current;

    private readonly Controller _app;
    private readonly Func<Rgb, string, Rgb?> _pickColor;
    private readonly Action<Button, Rgb> _paintSwatch;
    private readonly ToolTip _tips;

    private readonly CheckedListBox _sets = new() { Dock = DockStyle.Fill, IntegralHeight = false, CheckOnClick = false };
    private readonly ListBox _programs = new() { Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _programsHint = new() { AutoSize = true, MaximumSize = new(225, 0), ForeColor = SystemColors.GrayText };
    private readonly CheckBox _replace = new() { AutoSize = true, MaximumSize = new(230, 0) };
    private readonly Button _deleteSet = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(4, 1, 4, 1) };
    private readonly Button _resetSet = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(4, 1, 4, 1) };
    private readonly FlowLayoutPanel _combos = new() { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill };
    private readonly List<RadioButton> _comboButtons = [];
    private readonly Label _editHint = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Padding = new(0, 4, 0, 4) };
    private readonly KeyboardView _keyboard = new() { Dock = DockStyle.Fill, ClickMode = true };

    private readonly CheckBox _enabled = new() { AutoSize = true, MaximumSize = new(330, 0) };
    private readonly CheckBox _inProfile = new() { AutoSize = true, MaximumSize = new(330, 0) };
    private readonly NumericUpDown _delay = new() { Minimum = HintOptions.MinDelayMs, Maximum = HintOptions.MaxDelayMs, Increment = 50, Width = 70 };
    private readonly ComboBox _style = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly Button _color = new() { Width = 100, Height = 26, FlatStyle = FlatStyle.Flat, Margin = new(3) };
    private readonly ComboBox _others = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly NumericUpDown _dim = new() { Minimum = 5, Maximum = 80, Increment = 5, Width = 70 };
    private readonly NumericUpDown _blink = new() { Minimum = HintOptions.MinBlinkMs, Maximum = HintOptions.MaxBlinkMs, Increment = 50, Width = 70 };
    private readonly Button _modColor = new() { Width = 100, Height = 26, FlatStyle = FlatStyle.Flat, Margin = new(3) };
    private readonly CheckBox _shiftAlone = new() { AutoSize = true, MaximumSize = new(330, 0) };
    private readonly List<Control> _advanced = [];
    private readonly FlowLayoutPanel _dimRow = new() { AutoSize = true, WrapContents = false };
    private readonly FlowLayoutPanel _blinkRow = new() { AutoSize = true, WrapContents = false };

    private Mods _combo = Mods.Ctrl;
    private bool _loading;
    private bool _advancedMode;

    public HintsPage(Controller app, Func<Rgb, string, Rgb?> pickColor, Action<Button, Rgb> paintSwatch, ToolTip tips)
    {
        _app = app;
        _pickColor = pickColor;
        _paintSwatch = paintSwatch;
        _tips = tips;
        Dock = DockStyle.Fill;
        ColumnCount = 3;
        RowCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 250));
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 380));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(BuildSets(), 0, 0);
        Controls.Add(BuildEditor(), 1, 0);
        Controls.Add(BuildOptions(), 2, 0);
        app.ProfileChanged += RefreshAll;
        app.ShownChanged += RefreshAll;
        RefreshSets();
        RefreshAll();
    }

    private HintOptions Hints => _app.Hints;

    private HintSet? Set => _sets.SelectedIndex >= 0 && _sets.SelectedIndex < Hints.Sets.Count ? Hints.Sets[_sets.SelectedIndex] : null;

    // ---- layout ------------------------------------------------------------

    private static Button Btn(string text, EventHandler click)
    {
        var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new(4, 1, 4, 1) };
        b.Click += click;
        return b;
    }

    private TableLayoutPanel BuildSets()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var sets = new GroupBox { Text = T.Sets, Dock = DockStyle.Fill, Padding = new(8) };
        var setButtons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, Padding = new(0, 4, 0, 0) };
        setButtons.Controls.Add(Btn(T.NewSet, (_, _) => NewSet()));
        setButtons.Controls.Add(Btn(S.Copy, (_, _) => CopySet()));
        setButtons.Controls.Add(Btn(S.Rename, (_, _) => RenameSet()));
        _deleteSet.Text = S.Delete;
        _deleteSet.Click += (_, _) => DeleteSet();
        setButtons.Controls.Add(_deleteSet);
        _resetSet.Text = S.Reset;
        _resetSet.Click += (_, _) => ResetSet();
        setButtons.Controls.Add(_resetSet);
        _sets.SelectedIndexChanged += (_, _) => RefreshSet();
        _sets.ItemCheck += (_, e) =>
        {
            if (_loading || e.Index >= Hints.Sets.Count) return;
            Hints.Sets[e.Index].Enabled = e.NewValue == CheckState.Checked;
            _app.HintsEdited();
            BeginInvoke(RefreshKeyboard);
        };
        _tips.SetToolTip(_sets, T.SetsTip);
        sets.Controls.Add(_sets);
        sets.Controls.Add(setButtons);
        panel.Controls.Add(sets, 0, 0);

        var programs = new GroupBox { Text = T.Programs, Dock = DockStyle.Fill, Padding = new(8) };
        var programsFlow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        programsFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        programsFlow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        programsFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        programsFlow.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        programsFlow.Controls.Add(_programsHint);
        programsFlow.Controls.Add(_programs);
        var programButtons = new FlowLayoutPanel { AutoSize = true, Padding = new(0, 4, 0, 0) };
        programButtons.Controls.Add(Btn(S.AddRule, (_, _) => AddProgram()));
        programButtons.Controls.Add(Btn(S.RemoveRule, (_, _) => RemoveProgram()));
        programsFlow.Controls.Add(programButtons);
        _replace.Text = T.Replace;
        _replace.CheckedChanged += (_, _) => EditSet(s => s.ReplaceDefault = _replace.Checked);
        _tips.SetToolTip(_replace, T.ReplaceTip);
        programsFlow.Controls.Add(_replace);
        _advanced.Add(_replace);
        programs.Controls.Add(programsFlow);
        panel.Controls.Add(programs, 0, 1);
        return panel;
    }

    private TableLayoutPanel BuildEditor()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        for (int i = 0; i < HintOptions.Combinations.Count; ++i)
        {
            Mods mods = HintOptions.Combinations[i];
            var b = new RadioButton
            {
                Appearance = Appearance.Button, AutoSize = true, TextAlign = ContentAlignment.MiddleCenter,
                MinimumSize = new(70, 30), Margin = new(2), Tag = mods, Checked = mods == _combo,
            };
            b.CheckedChanged += (_, _) =>
            {
                if (!b.Checked) return;
                _combo = mods;
                RefreshKeyboard();
            };
            _comboButtons.Add(b);
            _combos.Controls.Add(b);
            if (i >= HintOptions.EverydayCombinations) _advanced.Add(b);
        }
        panel.Controls.Add(_combos, 0, 0);
        panel.Controls.Add(_editHint, 0, 1);
        _keyboard.KeyClicked += ToggleKey;
        panel.Controls.Add(_keyboard, 0, 2);
        var buttons = new FlowLayoutPanel { AutoSize = true, Padding = new(0, 4, 0, 0) };
        buttons.Controls.Add(Btn(T.ShowOnKeyboard, (_, _) => PreviewOnKeyboard()));
        buttons.Controls.Add(Btn(T.ClearCombo, (_, _) => ClearCombo()));
        panel.Controls.Add(buttons, 0, 3);
        return panel;
    }

    private FlowLayoutPanel BuildOptions()
    {
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        var box = new GroupBox { Text = T.HowTitle, Width = 345, AutoSize = true, Padding = new(8) };
        var inner = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };

        _enabled.Text = T.Enabled;
        _enabled.CheckedChanged += (_, _) => EditOptions(o => o.Enabled = _enabled.Checked);
        inner.Controls.Add(_enabled);
        _inProfile.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            _app.Active.Hints = _inProfile.Checked;
            _app.Edited();
        };
        _tips.SetToolTip(_inProfile, T.InProfileTip);
        inner.Controls.Add(_inProfile);

        var delayRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new(0, 6, 0, 0) };
        delayRow.Controls.Add(new Label { Text = T.Delay, AutoSize = true, Padding = new(0, 5, 4, 0) });
        delayRow.Controls.Add(_delay);
        delayRow.Controls.Add(new Label { Text = T.Ms, AutoSize = true, Padding = new(0, 5, 0, 0) });
        _delay.ValueChanged += (_, _) => EditOptions(o => o.DelayMs = (int)_delay.Value);
        _tips.SetToolTip(_delay, T.DelayTip);
        inner.Controls.Add(delayRow);

        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (string name in T.StyleNames) _style.Items.Add(name);
        foreach (string name in T.OthersNames) _others.Items.Add(name);
        AddRow(grid, T.Style, _style);
        _color.FlatAppearance.BorderColor = Color.Gray;
        AddRow(grid, T.Color, _color);
        AddRow(grid, T.Others, _others);
        _style.SelectedIndexChanged += (_, _) => EditOptions(o => o.Style = (HintStyle)Math.Max(0, _style.SelectedIndex));
        _others.SelectedIndexChanged += (_, _) => EditOptions(o => o.Others = (HintOthers)Math.Max(0, _others.SelectedIndex));
        _color.Click += (_, _) =>
        {
            if (_pickColor(Hints.Color, T.Color) is Rgb c) EditOptions(o => o.Color = c);
        };
        _modColor.FlatAppearance.BorderColor = Color.Gray;
        _modColor.Click += (_, _) =>
        {
            if (_pickColor(Hints.ModifierColor, T.ModColor) is Rgb c) EditOptions(o => o.ModifierColor = c);
        };
        Control modRow = AddRow(grid, T.ModColor, _modColor);
        _advanced.Add(modRow);
        _advanced.Add(_modColor);
        inner.Controls.Add(grid);

        _dimRow.Controls.Add(new Label { Text = T.Dim, AutoSize = true, Padding = new(0, 5, 4, 0) });
        _dimRow.Controls.Add(_dim);
        _dimRow.Controls.Add(new Label { Text = "%", AutoSize = true, Padding = new(0, 5, 0, 0) });
        _dim.ValueChanged += (_, _) => EditOptions(o => o.DimPercent = (int)_dim.Value);
        inner.Controls.Add(_dimRow);
        _blinkRow.Controls.Add(new Label { Text = T.Blink, AutoSize = true, Padding = new(0, 5, 4, 0) });
        _blinkRow.Controls.Add(_blink);
        _blinkRow.Controls.Add(new Label { Text = T.Ms, AutoSize = true, Padding = new(0, 5, 0, 0) });
        _blink.ValueChanged += (_, _) => EditOptions(o => o.BlinkMs = (int)_blink.Value);
        inner.Controls.Add(_blinkRow);
        _shiftAlone.Text = T.ShiftAlone;
        _shiftAlone.CheckedChanged += (_, _) => EditOptions(o => o.ShiftAlone = _shiftAlone.Checked);
        _tips.SetToolTip(_shiftAlone, T.ShiftAloneTip);
        inner.Controls.Add(_shiftAlone);
        _advanced.Add(_shiftAlone);
        box.Controls.Add(inner);
        flow.Controls.Add(box);

        var privacy = new Label { Text = T.Privacy, AutoSize = true, MaximumSize = new(340, 0), ForeColor = SystemColors.GrayText, Padding = new(4, 8, 0, 0) };
        flow.Controls.Add(privacy);
        return flow;
    }

    private static Label AddRow(TableLayoutPanel grid, string label, Control control)
    {
        var l = new Label { Text = label, AutoSize = true, Padding = new(0, 7, 4, 0) };
        grid.Controls.Add(l);
        grid.Controls.Add(control);
        return l;
    }

    // ---- state -------------------------------------------------------------

    /// <summary>Shows or hides the fine settings.</summary>
    public void SetAdvanced(bool on)
    {
        _advancedMode = on;
        foreach (Control c in _advanced) c.Visible = on;
        if (!on && !HintOptions.Combinations.Take(HintOptions.EverydayCombinations).Contains(_combo))
            _comboButtons[0].Checked = true;
        RefreshAll();
    }

    private void RefreshSets()
    {
        _loading = true;
        int index = Math.Max(0, _sets.SelectedIndex);
        _sets.BeginUpdate();
        _sets.Items.Clear();
        foreach (HintSet set in Hints.Sets) _sets.Items.Add(SetLabel(set), set.Enabled);
        _sets.EndUpdate();
        if (_sets.Items.Count > 0) _sets.SelectedIndex = Math.Min(index, _sets.Items.Count - 1);
        _loading = false;
        RefreshSet();
    }

    private static string SetLabel(HintSet set) =>
        set.Programs.Count == 0 ? $"{set.Name} — {T.Everywhere}" : set.Name;

    private void RefreshSet()
    {
        if (_loading) return;
        _loading = true;
        HintSet? set = Set;
        _programs.Items.Clear();
        if (set is not null) foreach (string p in set.Programs) _programs.Items.Add(p);
        _programsHint.Text = set is null ? "" : set.Programs.Count == 0 ? T.ProgramsEmpty : T.ProgramsSome;
        _replace.Checked = set?.ReplaceDefault ?? false;
        _replace.Enabled = set is not null && set.Programs.Count > 0;
        _resetSet.Visible = set is not null && HintOptions.BuiltIn(set.Id) is not null;
        _deleteSet.Enabled = set is not null && HintOptions.BuiltIn(set.Id) is null;
        _tips.SetToolTip(_deleteSet, _deleteSet.Enabled ? "" : T.BuiltInKept);
        _loading = false;
        RefreshKeyboard();
    }

    private void RefreshAll()
    {
        _loading = true;
        _enabled.Checked = Hints.Enabled;
        _inProfile.Text = string.Format(CultureInfo.CurrentCulture, T.InProfile, _app.Active.Name);
        _inProfile.Checked = _app.Active.Hints;
        _delay.Value = Math.Clamp(Hints.DelayMs, HintOptions.MinDelayMs, HintOptions.MaxDelayMs);
        _style.SelectedIndex = (int)Hints.Style;
        _others.SelectedIndex = (int)Hints.Others;
        _dim.Value = Math.Clamp(Hints.DimPercent, 5, 80);
        _blink.Value = Math.Clamp(Hints.BlinkMs, HintOptions.MinBlinkMs, HintOptions.MaxBlinkMs);
        _shiftAlone.Checked = Hints.ShiftAlone;
        _paintSwatch(_color, Hints.Color);
        _paintSwatch(_modColor, Hints.ModifierColor);
        _dimRow.Visible = _advancedMode && Hints.Others == HintOthers.Dim;
        _blinkRow.Visible = _advancedMode && Hints.Style == HintStyle.Blink;
        _loading = false;
        RefreshKeyboard();
    }

    private void RefreshKeyboard()
    {
        HintSet? set = Set;
        foreach (RadioButton b in _comboButtons)
        {
            var mods = (Mods)b.Tag!;
            int count = set?.KeysFor(mods).Count ?? 0;
            b.Text = count == 0 ? ModsText.Format(mods) : $"{ModsText.Format(mods)}  ({count})";
        }
        IReadOnlyList<string> keys = set?.KeysFor(_combo) ?? [];
        _editHint.Text = set is null ? "" :
            string.Format(CultureInfo.CurrentCulture, T.EditHint, ModsText.Format(_combo), set.Name) +
            (_combo == Mods.Shift && !Hints.ShiftAlone ? " " + T.ShiftOff : "");
        _keyboard.Show(_app.HintFrame(_combo, keys), _app.Letters(_app.Language));
        _keyboard.Select(keys);
    }

    // ---- editing -----------------------------------------------------------

    private void EditOptions(Action<HintOptions> edit)
    {
        if (_loading) return;
        edit(Hints);
        _app.HintsEdited();
        RefreshAll();
    }

    private void EditSet(Action<HintSet> edit)
    {
        if (_loading || Set is not HintSet set) return;
        edit(set);
        _app.HintsEdited();
    }

    private void ToggleKey(string id)
    {
        if (Set is not HintSet set) return;
        set.Toggle(_combo, id);
        _app.HintsEdited();
        RefreshKeyboard();
    }

    private void ClearCombo()
    {
        if (Set is not HintSet set || set.KeysFor(_combo).Count == 0) return;
        set.Combos.Remove(ModsText.Format(_combo));
        _app.HintsEdited();
        RefreshKeyboard();
    }

    private void PreviewOnKeyboard()
    {
        if (Set is not HintSet set) return;
        _app.PreviewHint(_combo, set.KeysFor(_combo));
    }

    private string? AskProgram()
    {
        using var dialog = new AppRuleDialog(_app.RecentApps, [], null);
        return dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.Rule?.Exe : null;
    }

    private void NewSet()
    {
        string? exe = AskProgram();
        if (exe is null) return;
        string name = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : exe;
        var set = new HintSet { Name = name, Programs = [exe] };
        set.Normalize();
        Hints.Sets.Add(set);
        _app.HintsEdited();
        RefreshSets();
        _sets.SelectedIndex = Hints.Sets.Count - 1;
    }

    private void CopySet()
    {
        if (Set is not HintSet set) return;
        HintSet copy = set.Clone(newId: true);
        copy.Name += S.CopySuffix;
        Hints.Sets.Add(copy);
        _app.HintsEdited();
        RefreshSets();
        _sets.SelectedIndex = Hints.Sets.Count - 1;
    }

    private void RenameSet()
    {
        if (Set is not HintSet set) return;
        string? name = Prompt.Show(FindForm()!, S.RenamePrompt, set.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        set.Name = name.Trim();
        set.Normalize();
        _app.HintsEdited();
        RefreshSets();
    }

    private void DeleteSet()
    {
        if (Set is not HintSet set || HintOptions.BuiltIn(set.Id) is not null) return;
        if (MessageBox.Show(FindForm(), string.Format(CultureInfo.CurrentCulture, T.DeleteConfirm, set.Name), S.AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Hints.Sets.Remove(set);
        _app.HintsEdited();
        RefreshSets();
    }

    private void ResetSet()
    {
        if (Set is not HintSet set || HintOptions.BuiltIn(set.Id) is not HintSet factory) return;
        if (MessageBox.Show(FindForm(), string.Format(CultureInfo.CurrentCulture, T.ResetConfirm, set.Name), S.AppName,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        factory.Enabled = set.Enabled;
        Hints.Sets[Hints.Sets.IndexOf(set)] = factory;
        _app.HintsEdited();
        RefreshSets();
    }

    private void AddProgram()
    {
        if (Set is not HintSet set) return;
        string? exe = AskProgram();
        if (exe is null) return;
        set.Programs.Add(exe);
        set.Normalize();
        _app.HintsEdited();
        RefreshSets();
    }

    private void RemoveProgram()
    {
        if (Set is not HintSet set || _programs.SelectedItem is not string exe) return;
        set.Programs.Remove(exe);
        _app.HintsEdited();
        RefreshSets();
    }
}

/// <summary>Text of the Hints tab.</summary>
internal sealed class HintText
{
    private static readonly Lazy<HintText> En = new(English), Ru = new(Russian);

    public static HintText Current => Strings.Current.Code == "ru" ? Ru.Value : En.Value;

    public required string Sets, SetsTip, NewSet, Programs, ProgramsEmpty, ProgramsSome, Replace, ReplaceTip, Everywhere,
        BuiltInKept, DeleteConfirm, ResetConfirm, EditHint, ShiftOff, ShowOnKeyboard, ClearCombo, HowTitle, Enabled,
        InProfile, InProfileTip, Delay, DelayTip, Ms, Style, Color, Others, ModColor, Dim, Blink, ShiftAlone,
        ShiftAloneTip, Privacy;

    public required string[] StyleNames, OthersNames;

    private static HintText Russian() => new()
    {
        Sets = "Наборы подсказок",
        SetsTip = "Галочка — набор используется. Набор без программ действует везде, набор с программами — только в них.",
        NewSet = "Новый…",
        Programs = "Программы набора",
        ProgramsEmpty = "Нет программ — набор действует везде.",
        ProgramsSome = "Набор действует, пока эта программа на переднем плане.",
        Replace = "Только этот набор — без общих",
        ReplaceTip = "В этой программе не показывать подсказки общих наборов (например, «Windows»), только этого.",
        Everywhere = "везде",
        BuiltInKept = "Встроенный набор нельзя удалить: снимите галочку, чтобы не использовать его.",
        DeleteConfirm = "Удалить набор «{0}»?",
        ResetConfirm = "Вернуть набору «{0}» клавиши и программы по умолчанию?",
        EditHint = "Щёлкните клавишу, чтобы добавить или убрать её из подсказок для {0} в наборе «{1}».",
        ShiftOff = "Подсказки для одного Shift выключены в «Все настройки».",
        ShowOnKeyboard = "Показать на клавиатуре",
        ClearCombo = "Очистить сочетание",
        HowTitle = "Подсказки сочетаний",
        Enabled = "Подсказывать сочетания (Ctrl, Alt, Win)",
        InProfile = "Подсказки в профиле «{0}»",
        InProfileTip = "В игровых профилях подсказки выключены: Ctrl там держат, чтобы присесть.",
        Delay = "Показывать через",
        DelayTip = "Подсказка появляется, если модификатор держать дольше. Быстрые Ctrl+C, Ctrl+V её не вызывают.",
        Ms = "мс",
        Style = "Вид:",
        Color = "Цвет подсказки:",
        Others = "Остальные клавиши:",
        ModColor = "Зажатые клавиши:",
        Dim = "Притушить до",
        Blink = "Период мигания",
        ShiftAlone = "Подсказки и для одного Shift",
        ShiftAloneTip = "При наборе заглавных клавиатура будет мигать подсказками; включайте, если нужны Shift+F6 и подобные.",
        Privacy = "Утилита спрашивает у Windows только, зажаты ли Ctrl, Alt, Shift, Win. Остальные нажатия не читаются и не записываются.",
        StyleNames = ["Цветом", "Миганием"],
        OthersNames = ["Оставить", "Притушить", "Погасить"],
    };

    private static HintText English() => new()
    {
        Sets = "Hint sets",
        SetsTip = "Checked sets are used. A set without programs applies everywhere; with programs, only in them.",
        NewSet = "New…",
        Programs = "Set programs",
        ProgramsEmpty = "No programs: the set applies everywhere.",
        ProgramsSome = "The set applies while this program is in front.",
        Replace = "Replace the common sets",
        ReplaceTip = "In this program show only this set's hints, not those of common sets such as Windows.",
        Everywhere = "everywhere",
        BuiltInKept = "A built-in set cannot be deleted: uncheck it to stop using it.",
        DeleteConfirm = "Delete the set \"{0}\"?",
        ResetConfirm = "Give the set \"{0}\" its default keys and programs back?",
        EditHint = "Click a key to add it to or remove it from the hints for {0} in \"{1}\".",
        ShiftOff = "Hints for Shift alone are off in All settings.",
        ShowOnKeyboard = "Show on the keyboard",
        ClearCombo = "Clear combination",
        HowTitle = "Shortcut hints",
        Enabled = "Show shortcut hints (Ctrl, Alt, Win)",
        InProfile = "Hints in the profile \"{0}\"",
        InProfileTip = "Game profiles have hints off: Ctrl is held there to crouch.",
        Delay = "Show after",
        DelayTip = "Hints appear when a modifier is held longer than this. Quick Ctrl+C, Ctrl+V do not show them.",
        Ms = "ms",
        Style = "Style:",
        Color = "Hint colour:",
        Others = "Other keys:",
        ModColor = "Held keys:",
        Dim = "Dim to",
        Blink = "Blink period",
        ShiftAlone = "Hints for Shift alone too",
        ShiftAloneTip = "Typing capitals will light hints; turn on if you need Shift+F6 and the like.",
        Privacy = "The utility asks Windows only whether Ctrl, Alt, Shift or Win is held. No other key is read or recorded.",
        StyleNames = ["Colour", "Blink"],
        OthersNames = ["Keep", "Dim", "Off"],
    };
}

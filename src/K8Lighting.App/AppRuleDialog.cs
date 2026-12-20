// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using K8Lighting.Core;

namespace K8Lighting.App;

/// <summary>Chooses a program (file name) and the profile to show while it is in the foreground.</summary>
internal sealed class AppRuleDialog : Form
{
    private static readonly Strings S = Strings.Current;
    private readonly ComboBox _exe = new() { Width = 260, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly ComboBox _profile = new() { Width = 260, DropDownStyle = ComboBoxStyle.DropDownList };

    public AppRule? Rule { get; private set; }

    public AppRuleDialog(IEnumerable<string> recentApps, IReadOnlyList<Profile> profiles, Profile? suggested, string? exe = null)
    {
        bool programOnly = profiles.Count == 0;
        Text = programOnly ? S.ProgramTitle : S.AppRuleTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9.5f);
        Padding = new(12);

        foreach (string app in recentApps) _exe.Items.Add(app);
        if (exe is not null) _exe.Text = exe;
        foreach (Profile p in profiles) _profile.Items.Add(p);
        _profile.DisplayMember = nameof(Profile.Name);
        _profile.SelectedItem = suggested ?? (profiles.Count > 0 ? profiles[0] : null);

        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        layout.Controls.Add(new Label { Text = S.AppRuleProgram, AutoSize = true, Padding = new(0, 6, 6, 0) }, 0, 0);
        var exeRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        exeRow.Controls.Add(_exe);
        var browse = new Button { Text = S.Browse, AutoSize = true };
        browse.Click += (_, _) => Browse();
        exeRow.Controls.Add(browse);
        layout.Controls.Add(exeRow, 1, 0);
        if (!programOnly)
        {
            layout.Controls.Add(new Label { Text = S.AppRuleProfile, AutoSize = true, Padding = new(0, 6, 6, 0) }, 0, 1);
            layout.Controls.Add(_profile, 1, 1);
            var hint = new Label { Text = S.AppRuleHint, AutoSize = true, MaximumSize = new(420, 0), ForeColor = SystemColors.GrayText, Padding = new(0, 8, 0, 0) };
            layout.Controls.Add(hint, 0, 2);
            layout.SetColumnSpan(hint, 2);
        }

        var ok = new Button { Text = S.Ok, AutoSize = true };
        var cancel = new Button { Text = S.Cancel, DialogResult = DialogResult.Cancel, AutoSize = true };
        ok.Click += (_, _) => Accept();
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new(0, 8, 0, 0) };
        buttons.Controls.AddRange([cancel, ok]);
        layout.Controls.Add(buttons, 0, 3);
        layout.SetColumnSpan(buttons, 2);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    private void Browse()
    {
        using var dialog = new OpenFileDialog { Filter = "*.exe|*.exe" };
        if (dialog.ShowDialog(this) == DialogResult.OK) _exe.Text = ProfileStore.FileName(dialog.FileName);
    }

    private void Accept()
    {
        string exe = ProfileStore.FileName(_exe.Text.Trim());
        if (exe.Length == 0) return;
        string profileId = "";
        if (_profile.Items.Count > 0)
        {
            if (_profile.SelectedItem is not Profile profile) return;
            profileId = profile.Id;
        }
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe += ".exe";
        Rule = new AppRule { Exe = exe, ProfileId = profileId };
        DialogResult = DialogResult.OK;
        Close();
    }
}

// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using K8Lighting.Core;

namespace K8Lighting.App;

/// <summary>Colour choice with the recommended K8 palette and a rating of the chosen colour.</summary>
internal sealed class ColorPicker : Form
{
    private static readonly Strings S = Strings.Current;
    private readonly Panel _preview = new() { Size = new(120, 56), BorderStyle = BorderStyle.FixedSingle, Margin = new(3, 3, 10, 3) };
    private readonly TextBox _hex = new() { Width = 90, MaxLength = 7 };
    private readonly Label _rating = new() { AutoSize = true, MaximumSize = new(420, 0), Padding = new(0, 4, 0, 4) };
    private readonly Button _clean = new() { AutoSize = true, Text = S.CleanTint };
    private bool _updating;

    public Rgb Color { get; private set; }

    public ColorPicker(string title, Rgb initial)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9.5f);
        Padding = new(12);

        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.Add(new Label { Text = S.PaletteTitle, AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        layout.Controls.Add(new Label { Text = S.PaletteHint, AutoSize = true, MaximumSize = new(440, 0), ForeColor = SystemColors.GrayText });

        var grid = new TableLayoutPanel { AutoSize = true, ColumnCount = 7, Margin = new(0, 6, 0, 6) };
        foreach (int level in new[] { 255, 128 })
        {
            foreach (Rgb full in ColorQuality.Palette)
            {
                Rgb c = new((byte)(full.R * level / 255), (byte)(full.G * level / 255), (byte)(full.B * level / 255));
                var b = new Button
                {
                    Size = new(56, 30), FlatStyle = FlatStyle.Flat, Margin = new(2),
                    BackColor = System.Drawing.Color.FromArgb(c.R, c.G, c.B),
                };
                b.FlatAppearance.BorderColor = System.Drawing.Color.DimGray;
                b.Click += (_, _) => Set(c);
                b.DoubleClick += (_, _) => Accept();
                grid.Controls.Add(b);
            }
        }
        layout.Controls.Add(grid);

        var current = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        current.Controls.Add(_preview);
        var hexColumn = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        hexColumn.Controls.Add(_hex);
        var other = new Button { Text = S.OtherColor, AutoSize = true };
        other.Click += (_, _) => PickOther();
        hexColumn.Controls.Add(other);
        current.Controls.Add(hexColumn);
        layout.Controls.Add(current);
        layout.Controls.Add(_rating);
        _clean.Click += (_, _) => Set(ColorQuality.Clean(Color));
        layout.Controls.Add(_clean);

        var ok = new Button { Text = S.Ok, DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = S.Cancel, DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new(0, 8, 0, 0) };
        buttons.Controls.AddRange([cancel, ok]);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;

        _hex.TextChanged += (_, _) =>
        {
            if (!_updating && Rgb.TryParse(_hex.Text, out Rgb c)) Set(c, fromText: true);
        };
        Set(initial);
    }

    private void Accept()
    {
        DialogResult = DialogResult.OK;
        Close();
    }

    private void PickOther()
    {
        using var dialog = new ColorDialog { FullOpen = true, AnyColor = true, Color = System.Drawing.Color.FromArgb(Color.R, Color.G, Color.B) };
        if (dialog.ShowDialog(this) == DialogResult.OK) Set(new(dialog.Color.R, dialog.Color.G, dialog.Color.B));
    }

    private void Set(Rgb c, bool fromText = false)
    {
        Color = c;
        _preview.BackColor = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
        if (!fromText)
        {
            _updating = true;
            _hex.Text = c.ToHex();
            _updating = false;
        }
        (string text, Color ink) = Describe(c);
        _rating.Text = text;
        _rating.ForeColor = ink;
        _clean.Visible = ColorQuality.HasFaintTint(c);
    }

    public static (string Text, Color Ink) Describe(Rgb c) => ColorQuality.Rate(c) switch
    {
        ColorRating.Good => (S.RatingGood, System.Drawing.Color.FromArgb(0, 130, 60)),
        ColorRating.Fair => (S.RatingFair, System.Drawing.Color.FromArgb(150, 110, 0)),
        _ => (ColorQuality.HasFaintTint(c) ? S.RatingTint : S.RatingMixed, System.Drawing.Color.FromArgb(190, 40, 30)),
    };
}

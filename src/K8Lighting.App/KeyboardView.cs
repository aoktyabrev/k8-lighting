// SPDX-License-Identifier: GPL-2.0-or-later
// Copyright 2026 Artem Oktyabrev
using System.Drawing.Drawing2D;
using K8Lighting.Core;

namespace K8Lighting.App;

/// <summary>Draws the K8 with the colours it will show and lets the user select keys.</summary>
internal sealed class KeyboardView : Control
{
    private const double UnitsWide = 18.5, UnitsHigh = 6.5;
    private static readonly Dictionary<string, string> Caps = new(StringComparer.Ordinal)
    {
        ["Escape"] = "Esc", ["PrintScreen"] = "PrtSc", ["ScrollLockAssistant"] = "ScrLk", ["Backlight"] = "☼",
        ["Backquote"] = "`", ["Minus"] = "-", ["Equal"] = "=", ["Backspace"] = "Backspace", ["Insert"] = "Ins",
        ["Home"] = "Home", ["PageUp"] = "PgUp", ["Tab"] = "Tab", ["BracketLeft"] = "[", ["BracketRight"] = "]",
        ["Backslash"] = "\\", ["Delete"] = "Del", ["End"] = "End", ["PageDown"] = "PgDn", ["CapsLock"] = "Caps",
        ["Semicolon"] = ";", ["Quote"] = "'", ["Enter"] = "Enter", ["ShiftLeft"] = "Shift", ["Comma"] = ",",
        ["Period"] = ".", ["Slash"] = "/", ["ShiftRight"] = "Shift", ["ArrowUp"] = "↑", ["ControlLeft"] = "Ctrl",
        ["MetaLeft"] = "Win", ["AltLeft"] = "Alt", ["Space"] = "", ["AltRight"] = "Alt", ["MetaRight"] = "Win",
        ["Fn"] = "Fn", ["ControlRight"] = "Ctrl", ["ArrowLeft"] = "←", ["ArrowDown"] = "↓", ["ArrowRight"] = "→",
    };

    private Rgb[] _colors = new Rgb[KeyMap.Count];
    private LetterLayout _letters = LetterLayout.Standard(Lang.En);
    private readonly HashSet<string> _selection = new(StringComparer.Ordinal);
    private Point? _dragStart;
    private Rectangle _band;

    public event EventHandler? SelectionChanged;

    /// <summary>In click mode a click on a key raises <see cref="KeyClicked"/> instead of selecting.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool ClickMode { get; set; }

    public event Action<string>? KeyClicked;

    public KeyboardView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw, true);
        BackColor = Color.FromArgb(28, 30, 34);
    }

    public IReadOnlyCollection<string> Selection => _selection;

    public static string CapLabel(Key key) => Caps.TryGetValue(key.Id, out string? label) ? label : key.Name;

    public void Show(Rgb[] colors, LetterLayout letters)
    {
        _colors = colors;
        _letters = letters;
        Invalidate();
    }

    public void Select(IEnumerable<string> ids, bool add = false)
    {
        if (!add) _selection.Clear();
        _selection.UnionWith(ids);
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private (float Unit, PointF Origin) Scale()
    {
        float unit = (float)Math.Min((Width - 16) / UnitsWide, (Height - 16) / UnitsHigh);
        var origin = new PointF((float)((Width - unit * UnitsWide) / 2), (float)((Height - unit * UnitsHigh) / 2));
        return (Math.Max(unit, 1), origin);
    }

    private static RectangleF KeyRect(Key key, float unit, PointF origin)
    {
        float gap = unit * 0.07f;
        return new RectangleF(origin.X + (float)key.X * unit + gap, origin.Y + (float)key.Y * unit + gap,
            (float)key.Width * unit - 2 * gap, (float)key.Height * unit - 2 * gap);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var (unit, origin) = Scale();
        using var font = new Font(Font.FontFamily, Math.Max(6f, unit * 0.22f), FontStyle.Bold, GraphicsUnit.Pixel);
        using var small = new Font(Font.FontFamily, Math.Max(5f, unit * 0.18f), FontStyle.Regular, GraphicsUnit.Pixel);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        foreach (Key key in KeyMap.Keys)
        {
            RectangleF r = KeyRect(key, unit, origin);
            Rgb c = _colors[key.Led];
            Color light = Color.FromArgb(c.R, c.G, c.B);
            using GraphicsPath path = Rounded(r, unit * 0.12f);
            using (var fill = new SolidBrush(Color.FromArgb(44, 47, 54))) g.FillPath(fill, path);
            // The lit legend area: a glow of the key colour over the dark cap.
            RectangleF glow = RectangleF.Inflate(r, -unit * 0.06f, -unit * 0.06f);
            using (GraphicsPath glowPath = Rounded(glow, unit * 0.09f))
            using (var brush = new LinearGradientBrush(glow, Color.FromArgb(230, light), Color.FromArgb(150, light), 90f))
                g.FillPath(brush, glowPath);
            bool selected = _selection.Contains(key.Id);
            using (var pen = new Pen(selected ? Color.White : Color.FromArgb(70, 0, 0, 0), selected ? Math.Max(2f, unit * 0.06f) : 1f))
                g.DrawPath(pen, path);
            string text = _letters.Labels.TryGetValue(key.Id, out string? letter) ? letter : CapLabel(key);
            double luminance = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
            using var ink = new SolidBrush(luminance > 140 ? Color.FromArgb(25, 25, 25) : Color.FromArgb(240, 240, 240));
            g.DrawString(text, text.Length > 2 ? small : font, ink, r, format);
        }
        if (_dragStart is not null)
        {
            using var band = new Pen(Color.White) { DashStyle = DashStyle.Dash };
            g.DrawRectangle(band, _band);
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private Key? HitTest(Point p)
    {
        var (unit, origin) = Scale();
        return KeyMap.Keys.FirstOrDefault(k => KeyRect(k, unit, origin).Contains(p));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        if (ClickMode)
        {
            if (HitTest(e.Location) is Key clicked) KeyClicked?.Invoke(clicked.Id);
            return;
        }
        bool add = (ModifierKeys & Keys.Control) != 0;
        if (HitTest(e.Location) is Key key)
        {
            if (add)
            {
                if (!_selection.Remove(key.Id)) _selection.Add(key.Id);
                Invalidate();
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
            else Select([key.Id]);
            return;
        }
        _dragStart = e.Location;
        _band = new Rectangle(e.Location, Size.Empty);
        if (!add) Select([]);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragStart is not Point start) return;
        _band = Rectangle.FromLTRB(Math.Min(start.X, e.X), Math.Min(start.Y, e.Y), Math.Max(start.X, e.X), Math.Max(start.Y, e.Y));
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragStart is null) return;
        _dragStart = null;
        var (unit, origin) = Scale();
        var hit = KeyMap.Keys.Where(k => _band.IntersectsWith(Rectangle.Round(KeyRect(k, unit, origin)))).Select(k => k.Id).ToList();
        Select(hit, add: true);
    }
}

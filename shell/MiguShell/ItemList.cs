using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace MiguShell;

public enum ItemKind { Entry, Folder, Back, Separator, Header, Action }

public sealed class ListItem
{
    public string Text { get; init; } = "";
    public string? Sub { get; init; }
    public Bitmap? Icon { get; set; }
    public Func<Bitmap?>? IconLoader { get; init; }
    public ItemKind Kind { get; init; } = ItemKind.Entry;
    public object? Tag { get; init; }
    public bool Selectable => Kind is ItemKind.Entry or ItemKind.Folder or ItemKind.Back or ItemKind.Action;
}

/// <summary>An owner-drawn, keyboard-friendly list used for both columns of the Start menu.</summary>
internal sealed class ItemList : Control
{
    private List<ListItem> _items = new();
    private int _hover = -1, _selected = -1, _scroll;
    private Theme _theme;

    public int RowHeight96 { get; set; } = 40;
    public int IconSize96 { get; set; } = 32;
    public bool RightColumnStyle { get; set; }
    public event Action<ListItem, MouseButtons, Point>? ItemClicked;

    public ItemList(Theme theme)
    {
        _theme = theme;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false); // keep keyboard focus in the search box
        TabStop = false;
    }

    public Theme Theme { get => _theme; set { _theme = value; Invalidate(); } }
    private float Dpi => DeviceDpi / 96f;
    private int RowH(ListItem it) => (int)((it.Kind == ItemKind.Separator ? 9 : it.Kind == ItemKind.Header ? 26 : RowHeight96) * Dpi);

    public IReadOnlyList<ListItem> Items => _items;

    public void SetItems(List<ListItem> items, bool selectFirst = false)
    {
        _items = items;
        _scroll = 0;
        _hover = -1;
        _selected = selectFirst ? NextSelectable(-1, 1) : -1;
        Invalidate();
    }

    public ListItem? SelectedItem => _selected >= 0 && _selected < _items.Count ? _items[_selected] : null;

    public void MoveSelection(int dir)
    {
        int next = NextSelectable(_selected, dir);
        if (next >= 0) { _selected = next; EnsureVisible(next); Invalidate(); }
    }

    private int NextSelectable(int from, int dir)
    {
        for (int i = from + dir; i >= 0 && i < _items.Count; i += dir)
            if (_items[i].Selectable) return i;
        return from;
    }

    private int TotalHeight() { int h = 0; foreach (var it in _items) h += RowH(it); return h; }

    private Rectangle RowRect(int index)
    {
        int y = -_scroll;
        for (int i = 0; i < index; i++) y += RowH(_items[i]);
        return new Rectangle(0, y, Width, RowH(_items[index]));
    }

    private void EnsureVisible(int index)
    {
        var r = RowRect(index);
        if (r.Top < 0) _scroll += r.Top;
        else if (r.Bottom > Height) _scroll += r.Bottom - Height;
        ClampScroll();
    }

    private void ClampScroll() => _scroll = Math.Max(0, Math.Min(_scroll, Math.Max(0, TotalHeight() - Height)));

    private int HitTest(Point p)
    {
        int y = -_scroll;
        for (int i = 0; i < _items.Count; i++)
        {
            int h = RowH(_items[i]);
            if (p.Y >= y && p.Y < y + h) return _items[i].Selectable ? i : -1;
            y += h;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h != _hover) { _hover = h; if (h >= 0) _selected = h; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        int h = HitTest(e.Location);
        if (h >= 0) ItemClicked?.Invoke(_items[h], e.Button, PointToScreen(e.Location));
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _scroll -= e.Delta / 120 * (int)(RowHeight96 * Dpi * 2);
        ClampScroll();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float s = Dpi;
        int pad = (int)(8 * s);
        using var font = new Font("Segoe UI", RightColumnStyle ? 9.5f : 10f);
        using var subFont = new Font("Segoe UI", 8.5f);
        using var headFont = new Font("Segoe UI Semibold", 9f);

        int y = -_scroll;
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            int h = RowH(it);
            if (y + h < 0) { y += h; continue; }
            if (y > Height) break;
            var row = new Rectangle(pad / 2, y, Width - pad, h);

            if (it.Kind == ItemKind.Separator)
            {
                using var pen = new Pen(_theme.Separator, Math.Max(1, s));
                g.DrawLine(pen, row.Left + pad, y + h / 2, row.Right - pad, y + h / 2);
                y += h; continue;
            }
            if (it.Kind == ItemKind.Header)
            {
                TextRenderer.DrawText(g, it.Text, headFont, new Rectangle(row.Left + pad, y, row.Width - pad, h), _theme.SubText,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                y += h; continue;
            }

            if (i == _selected || i == _hover)
            {
                using var b = new SolidBrush(i == _selected ? _theme.Selected : _theme.Hover);
                using var path = Rounded(row, (int)(4 * s));
                g.FillPath(b, path);
            }

            int icon = (int)(IconSize96 * s);
            int x = row.Left + pad;
            if (it.Icon == null && it.IconLoader != null) it.Icon = it.IconLoader();
            if (it.Icon != null)
                g.DrawImage(it.Icon, new Rectangle(x, y + (h - icon) / 2, icon, icon));
            else if (it.Kind == ItemKind.Folder || it.Kind == ItemKind.Back)
                DrawGlyph(g, it.Kind == ItemKind.Back ? "" : "", new Rectangle(x, y + (h - icon) / 2, icon, icon));
            if (icon > 0) x += icon + pad;

            var textRect = new Rectangle(x, y, row.Right - x - pad, h);
            if (it.Sub != null)
            {
                var top = new Rectangle(textRect.X, y + h / 2 - (int)(17 * s), textRect.Width, (int)(18 * s));
                var bot = new Rectangle(textRect.X, y + h / 2, textRect.Width, (int)(16 * s));
                TextRenderer.DrawText(g, it.Text, font, top, _theme.Text, TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, it.Sub, subFont, bot, _theme.SubText, TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, it.Text, font, textRect, _theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            if (it.Kind == ItemKind.Folder)
                DrawGlyph(g, "", new Rectangle(row.Right - (int)(24 * s), y + (h - (int)(14 * s)) / 2, (int)(14 * s), (int)(14 * s)));
            y += h;
        }

        // slim scrollbar
        int total = TotalHeight();
        if (total > Height)
        {
            int barH = Math.Max((int)(30 * s), Height * Height / total);
            int barY = (int)((long)_scroll * (Height - barH) / (total - Height));
            using var b = new SolidBrush(Color.FromArgb(110, _theme.SubText));
            using var path = Rounded(new Rectangle(Width - (int)(5 * s), barY, (int)(3 * s), barH), (int)(2 * s));
            g.FillPath(b, path);
        }
    }

    private void DrawGlyph(Graphics g, string glyph, Rectangle r)
    {
        using var f = new Font("Segoe Fluent Icons", r.Height * 0.55f, GraphicsUnit.Pixel);
        var font = f.Name == "Segoe Fluent Icons" ? f : new Font("Segoe MDL2 Assets", r.Height * 0.55f, GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, glyph, font, r, _theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        if (!ReferenceEquals(font, f)) font.Dispose();
    }

    internal static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        if (radius <= 0) { p.AddRectangle(r); return p; }
        int d = radius * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>A flat, theme-aware button with an optional icon glyph.</summary>
internal sealed class FlatButton : Control
{
    private bool _hover;
    public Theme Theme { get; set; }
    public string Glyph { get; set; } = "";
    public bool Bold { get; set; }
    public Color? Fill { get; set; }

    public FlatButton(Theme theme)
    {
        Theme = theme;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Default;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        float s = DeviceDpi / 96f;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        var fill = Fill ?? (_hover ? Theme.Hover : BackColor);
        if (Fill != null && _hover) fill = Theme.Blend(Fill.Value, Color.White, 0.12);
        using (var b = new SolidBrush(fill))
        using (var path = ItemList.Rounded(r, (int)(4 * s)))
            g.FillPath(b, path);

        int x = (int)(10 * s);
        if (Glyph.Length > 0)
        {
            using var gf = new Font("Segoe MDL2 Assets", 11f);
            var gr = new Rectangle(x, 0, (int)(18 * s), Height);
            TextRenderer.DrawText(g, Glyph, gf, gr, Fill != null ? Color.White : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            x += (int)(24 * s);
        }
        if (Text.Length > 0)
        {
            using var f = new Font("Segoe UI", 9.5f, Bold ? FontStyle.Bold : FontStyle.Regular);
            TextRenderer.DrawText(g, Text, f, new Rectangle(x, 0, Width - x - (int)(6 * s), Height), Fill != null ? Color.White : Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

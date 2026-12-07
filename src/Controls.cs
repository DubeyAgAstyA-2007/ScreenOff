// Custom-drawn controls for the ScreenOff window: cards, buttons, switches, combo box, screen map and state picture.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;


// Rounded card with optional hairline dividers between rows.
class Card : Panel
{
    public int Radius = 8;
    public int[] Dividers = new int[0];
    public float Glow; // 0-1: accent border that draws the eye to this card

    public Card()
    {
        DoubleBuffered = true;
        ResizeRedraw = true; // the rounded border follows the width
        BackColor = Theme.Back;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius))
        {
            using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, path);
            using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, path);
        }
        if (Glow > 0)
            using (var path = Theme.Round(new RectangleF(1.5f, 1.5f, Width - 3.5f, Height - 3.5f), Radius))
            using (var pen = new Pen(Color.FromArgb((int)(255 * Glow), Theme.Accent), 3f))
                g.DrawPath(pen, path);
        g.SmoothingMode = SmoothingMode.None;
        using (var pen = new Pen(Theme.Line))
            foreach (int y in Dividers)
                if (y > 0) g.DrawLine(pen, Radius * 2, y, Width - Radius * 2, y);
    }
}

// Rounded accent button with hover, pressed and keyboard-focus states.
class PillButton : Button
{
    bool hover, down;
    public bool Secondary, Halo, Lit;

    public PillButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Font = new Font("Segoe UI Semibold", 11f);
        Cursor = Cursors.Hand;
    }

    protected override void OnTextChanged(EventArgs e) { AccessibleName = Text; base.OnTextChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { hover = down = false; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent != null ? Parent is Card ? Theme.Panel : Parent.BackColor : Theme.Back);
        float inset = down ? 2f : 0f;
        if (Halo)
        {
            float m = Height * 0.15f;
            var r = new RectangleF(m + inset, m + inset, Width - 1 - (m + inset) * 2, Height - 1 - (m + inset) * 2);
            if (Lit)
            {
                using (var glow = new SolidBrush(Color.FromArgb(22, Theme.Accent)))
                    for (int i = 1; i <= 6; i++)
                    {
                        var gr = RectangleF.Inflate(r, m * i / 7f, m * i / 7f); // /7 keeps the outer ring off the edge
                        using (var gp = Theme.Round(gr, gr.Height / 2f)) g.FillPath(glow, gp);
                    }
            }
            using (var path = Theme.Round(r, r.Height / 2f))
            {
                Color fill = !Enabled ? Theme.Line
                    : Lit ? (hover ? Theme.AccentHover : Theme.Accent)
                    : Theme.Mix(Theme.Panel, Theme.Accent, hover ? 0.30f : 0.18f);
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (Enabled && !Lit)
                    using (var pen = new Pen(Theme.Mix(Theme.Panel, Theme.Accent, 0.45f), 1f)) g.DrawPath(pen, path);
            }
            if (Focused && ShowFocusCues)
            {
                var fr = RectangleF.Inflate(r, 2f, 2f);
                using (var focus = Theme.Round(fr, fr.Height / 2f))
                using (var pen = new Pen(Theme.Ink, 2)) g.DrawPath(pen, focus);
            }
            Color ink = !Enabled ? Theme.Muted : Lit ? Theme.OnAccent : Theme.Ink;
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        var pill = new RectangleF(4 + inset, 4 + inset, Width - 9 - inset * 2, Height - 9 - inset * 2);
        using (var path = Theme.Round(pill, pill.Height / 2))
        using (var b = new SolidBrush(!Enabled ? Theme.Line
                   : Secondary ? (hover ? Theme.Mix(Theme.Line, Theme.Ink, 0.12f) : Theme.Line)
                   : hover ? Theme.AccentHover : Theme.Accent))
            g.FillPath(b, path);
        if (Focused && ShowFocusCues)
            using (var focus = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), (Height - 3) / 2f))
            using (var pen = new Pen(Theme.Ink, 2)) g.DrawPath(pen, focus);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? Theme.Muted : Secondary ? Theme.Ink : Theme.OnAccent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

// Three-line menu button.
class Burger : Button
{
    bool hover;

    public Burger()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Back);
        if (hover)
            using (var path = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Height * 0.15f))
            using (var b = new SolidBrush(Theme.Raised)) g.FillPath(b, path);
        if (Focused && ShowFocusCues)
            using (var focus = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), Height * 0.15f))
            using (var pen = new Pen(Theme.Ink, 1.5f)) g.DrawPath(pen, focus);
        float w = Height * 0.45f, x = (Width - w) / 2, gap = Height * 0.16f, y = Height / 2f;
        using (var pen = new Pen(Theme.Ink, Math.Max(1.5f, Height / 22f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            for (int i = -1; i <= 1; i++) g.DrawLine(pen, x, y + i * gap, x + w, y + i * gap);
    }
}

// Side menu entry. A RadioButton underneath, so arrow keys and screen readers work.
class NavItem : RadioButton
{
    public NavItem()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Back);
        if (Checked)
        {
            using (var path = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Height * 0.15f))
            using (var b = new SolidBrush(Theme.Raised)) g.FillPath(b, path);
            using (var path = Theme.Round(new RectangleF(1, Height * 0.28f, Height * 0.09f, Height * 0.44f), 2))
            using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
        }
        if (Focused && ShowFocusCues)
            using (var focus = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), Height * 0.15f))
            using (var pen = new Pen(Theme.Ink, 1.5f)) g.DrawPath(pen, focus);
        var r = ClientRectangle;
        r.X += Height / 2;
        r.Width -= Height / 2;
        TextRenderer.DrawText(g, Text, Font, r, Checked ? Theme.Ink : Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
}

// Windows-style on/off switch. A CheckBox underneath, so Space, Tab and screen readers work.
class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.CheckButton;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Panel);
        float h = Height - 9, w = Math.Min(Width - 9, h * 2f); // 4.5px margin: room for the focus ring
        var track = new RectangleF(Width - w - 4.5f, 4.5f, w, h);
        using (var path = Theme.Round(track, h / 2))
        {
            if (Checked) using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
            else using (var pen = new Pen(Theme.Muted, 1.5f)) g.DrawPath(pen, path);
        }
        float k = h * 0.56f, kx = Checked ? track.Right - k - (h - k) / 2 : track.X + (h - k) / 2;
        using (var b = new SolidBrush(Checked ? Theme.OnAccent : Theme.Ink)) g.FillEllipse(b, kx, track.Y + (h - k) / 2, k, k);
        if (Focused && ShowFocusCues)
            using (var focus = Theme.Round(RectangleF.Inflate(track, 2.5f, 2.5f), h / 2 + 2.5f))
            using (var pen = new Pen(Theme.Ink, 1.5f)) g.DrawPath(pen, focus);
    }
}

// Check box drawn in the theme. A CheckBox underneath, so Space, Tab and screen readers work.
class TickBox : CheckBox
{
    public TickBox()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Panel);
        float s = Height * 0.7f, y = (Height - s) / 2;
        var box = new RectangleF(4.5f, y, s, s); // room for the focus ring
        using (var path = Theme.Round(box, s * 0.22f))
        {
            if (Checked && Enabled) using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
            else using (var pen = new Pen(Enabled ? Theme.Ink : Theme.Line, 1.5f)) g.DrawPath(pen, path);
        }
        if (Checked)
            using (var pen = new Pen(Enabled ? Theme.OnAccent : Theme.Muted, Math.Max(1.5f, s / 9f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(box.X + s * 0.25f, y + s * 0.52f), new PointF(box.X + s * 0.43f, y + s * 0.7f), new PointF(box.X + s * 0.76f, y + s * 0.32f) });
        if (Focused && ShowFocusCues)
            using (var focus = Theme.Round(RectangleF.Inflate(box, 2.5f, 2.5f), s * 0.22f + 2.5f))
            using (var pen = new Pen(Theme.Ink, 1.5f)) g.DrawPath(pen, focus);
        int tx = (int)(box.Right + Height * 0.35f);
        var r = new Rectangle(tx, 0, Math.Max(0, Width - tx), Height);
        TextRenderer.DrawText(g, Text, Font, r, Enabled ? Theme.Ink : Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }
}

// Accent colour choice. A RadioButton underneath, so arrow keys and screen readers work.
class Swatch : RadioButton
{
    readonly Color color;

    public Swatch(Color color, string name)
    {
        this.color = color;
        AccessibleName = name;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Panel);
        float pad = Width * 0.18f;
        using (var b = new SolidBrush(color)) g.FillEllipse(b, pad, pad, Width - pad * 2 - 1, Height - pad * 2 - 1);
        if (Checked || (Focused && ShowFocusCues))
            using (var pen = new Pen(Theme.Ink, 2f)) g.DrawEllipse(pen, 2, 2, Width - 5, Height - 5);
    }
}

// Dark dropdown: the list and the closed box both draw in the theme.
class DarkCombo : ComboBox
{
    public DarkCombo()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        DrawMode = DrawMode.OwnerDrawFixed;
        BackColor = Theme.Back;
        ForeColor = Theme.Ink;
        Cursor = Cursors.Hand;
    }

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    // Selection changes repaint parts of the box without WM_PAINT; redraw the theme over them.
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    // Repaint the closed box: theme border and a chevron instead of the classic white arrow button.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x020A && !DroppedDown) // WM_MOUSEWHEEL on a closed box: scroll the page, never change the choice
        {
            for (var p = Parent; p != null; p = p.Parent)
                if (p is ScrollableControl && ((ScrollableControl)p).AutoScroll) { SendMessage(p.Handle, m.Msg, m.WParam, m.LParam); break; }
            return;
        }
        base.WndProc(ref m);
        if (m.Msg != 0x000F) return; // WM_PAINT
        using (var g = Graphics.FromHwnd(Handle))
        {
            int arrow = SystemInformation.VerticalScrollBarWidth + 4;
            using (var b = new SolidBrush(Theme.Back)) g.FillRectangle(b, Width - arrow - 1, 1, arrow, Height - 2);
            using (var pen = new Pen(Focused ? Theme.Ink : Theme.Line)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = Width - arrow / 2f - 2, cy = Height / 2f, k = Height * 0.12f;
            using (var pen = new Pen(Theme.Muted, 1.6f)) g.DrawLines(pen, new[] { new PointF(cx - k, cy - k / 2), new PointF(cx, cy + k / 2), new PointF(cx + k, cy - k / 2) });
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
        using (var b = new SolidBrush(selected ? Theme.Mix(Theme.Back, Theme.Accent, 0.25f) : Theme.Back))
            e.Graphics.FillRectangle(b, e.Bounds);
        var r = e.Bounds;
        r.X += 6;
        r.Width -= 6;
        TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, r, Theme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        // No dotted focus rectangle: the Ink border drawn in WndProc already marks focus.
    }
}

// A small laptop drawing: lit screen when on, dark screen with a moon when off.
// The screens as Windows arranges them. Click, Space or Enter switches one between "turns off" and "stays on".
class ScreenMap : Control
{
    public List<MonitorInfo> All = new List<MonitorInfo>();
    public int Selected;
    public event Action<MonitorInfo> Toggled;
    public event EventHandler SelectedChanged;

    public ScreenMap()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.List;
    }

    public MonitorInfo Current { get { return Selected < All.Count ? All[Selected] : null; } }

    public void Set(List<MonitorInfo> all)
    {
        All = all;
        Selected = Math.Max(0, Math.Min(Selected, all.Count - 1));
        Describe();
        Invalidate();
    }

    void Describe()
    {
        var m = Current;
        AccessibleDescription = m == null ? null : Screens.Name(m) + (Screens.TurnsOff(m, All) ? ": turns off" : ": stays on");
    }

    // Each screen's box, scaled to fit with the real positions kept.
    RectangleF[] Boxes()
    {
        var r = new RectangleF[All.Count];
        if (All.Count == 0) return r;
        Rectangle u = All[0].Bounds;
        foreach (var m in All) u = Rectangle.Union(u, m.Bounds);
        float k = Math.Min((Width - 8f) / Math.Max(1, u.Width), (Height - 8f) / Math.Max(1, u.Height));
        float ox = (Width - u.Width * k) / 2, oy = (Height - u.Height * k) / 2;
        for (int i = 0; i < All.Count; i++)
        {
            var b = All[i].Bounds;
            r[i] = RectangleF.Inflate(new RectangleF(ox + (b.X - u.X) * k, oy + (b.Y - u.Y) * k, b.Width * k, b.Height * k), -3, -3);
        }
        return r;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Panel);
        var boxes = Boxes();
        var dimText = Color.FromArgb(214, 216, 226); // on the "screen off" dark in both themes
        for (int i = 0; i < boxes.Length; i++)
        {
            bool off = Screens.TurnsOff(All[i], All);
            using (var path = Theme.Round(boxes[i], 6))
            {
                using (var b = new SolidBrush(off ? Theme.Night : Theme.Mix(Theme.Panel, Theme.Accent, 0.22f))) g.FillPath(b, path);
                using (var pen = new Pen(off ? Theme.Line : Theme.Accent, 1.5f)) g.DrawPath(pen, path);
            }
            if (i == Selected && Focused && ShowFocusCues)
                using (var focus = Theme.Round(RectangleF.Inflate(boxes[i], 2.5f, 2.5f), 8.5f))
                using (var pen = new Pen(Theme.Ink, 2f)) g.DrawPath(pen, focus);
            var text = Screens.Name(All[i]) + "\n" + (off ? "\u263E Turns off" : "Stays on");
            TextRenderer.DrawText(g, text, Font, Rectangle.Round(RectangleF.Inflate(boxes[i], -4, -4)), off ? dimText : Theme.Ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    void Pick(int i, bool toggle)
    {
        if (i < 0 || i >= All.Count) return;
        if (i != Selected) { Selected = i; if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); }
        if (toggle && Toggled != null) Toggled(All[i]);
        Describe();
        Invalidate();
        AccessibilityNotifyClients(AccessibleEvents.DescriptionChange, -1);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        var boxes = Boxes();
        for (int i = 0; i < boxes.Length; i++) if (boxes[i].Contains(e.Location)) { Pick(i, true); return; }
    }

    protected override bool IsInputKey(Keys k)
    {
        return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) Pick(Selected - 1, false);
        else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) Pick(Selected + 1, false);
        else if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) Pick(Selected, true);
        else base.OnKeyDown(e);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
}

class StateArt : Control
{
    bool off;
    public bool Off { get { return off; } set { off = value; AccessibleName = value ? "Laptop screen off" : "Laptop screen on"; Invalidate(); } }

    public StateArt()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AccessibleRole = AccessibleRole.Graphic;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Panel);
        float w = Width, h = Height;
        var bezel = new RectangleF(w * 0.1f, 0, w * 0.8f, h * 0.78f);
        using (var path = Theme.Round(bezel, 6))
        using (var b = new SolidBrush(Theme.Ink)) g.FillPath(b, path);
        var screen = RectangleF.Inflate(bezel, -4, -4);
        using (var path = Theme.Round(screen, 3))
        using (var b = off ? (Brush)new SolidBrush(Theme.Night)
                           : new LinearGradientBrush(screen, Theme.Lit, Color.FromArgb(70, 110, 220), 90f))
            g.FillPath(b, path);
        using (var path = Theme.Round(new RectangleF(0, h * 0.84f, w - 1, h * 0.12f), 2))
        using (var b = new SolidBrush(Theme.Ink)) g.FillPath(b, path);

        if (off)
        {
            float d = screen.Height * 0.55f, cx = screen.X + screen.Width / 2 - d / 2, cy = screen.Y + screen.Height / 2 - d / 2;
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, cx, cy, d, d);
            using (var b = new SolidBrush(Theme.Night)) g.FillEllipse(b, cx + d * 0.32f, cy - d * 0.12f, d * 0.9f, d * 0.9f);
        }
    }
}

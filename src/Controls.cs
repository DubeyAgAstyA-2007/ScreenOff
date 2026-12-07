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
    readonly int rgb;

    public Swatch(int rgb, string name)
    {
        this.rgb = rgb;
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
        using (var b = new SolidBrush(Theme.Shade(rgb))) g.FillEllipse(b, pad, pad, Width - pad * 2 - 1, Height - pad * 2 - 1);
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

    [StructLayout(LayoutKind.Sequential)]
    struct PAINTSTRUCT
    {
        public IntPtr hdc;
        public int fErase, rcLeft, rcTop, rcRight, rcBottom, fRestore, fIncUpdate;
        public int r0, r1, r2, r3, r4, r5, r6, r7;
    }

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr BeginPaint(IntPtr hwnd, out PAINTSTRUCT ps);
    [DllImport("user32.dll")] static extern bool EndPaint(IntPtr hwnd, ref PAINTSTRUCT ps);

    // Selection changes repaint parts of the box without WM_PAINT; redraw the theme over them.
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnDropDown(EventArgs e) { base.OnDropDown(e); Invalidate(); }
    protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }

    void PaintBox(IntPtr hdc)
    {
        if (hdc == IntPtr.Zero) return;
        using (var g = Graphics.FromHdc(hdc))
        {
            using (var b = new SolidBrush(Theme.Back)) g.FillRectangle(b, 0, 0, Width, Height);
            using (var pen = new Pen(Focused ? Theme.Ink : Theme.Line)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            int arrow = SystemInformation.VerticalScrollBarWidth + 4;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = Width - arrow / 2f - 2, cy = Height / 2f, k = Height * 0.12f;
            using (var pen = new Pen(Theme.Muted, 1.6f)) g.DrawLines(pen, new[] { new PointF(cx - k, cy - k / 2), new PointF(cx, cy + k / 2), new PointF(cx + k, cy - k / 2) });
            if (SelectedIndex >= 0 && SelectedIndex < Items.Count)
            {
                var r = new Rectangle(6, 1, Math.Max(0, Width - arrow - 7), Math.Max(0, Height - 2));
                TextRenderer.DrawText(g, Items[SelectedIndex].ToString(), Font, r, Enabled ? Theme.Ink : Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    // Paint inside BeginPaint so WS_EX_COMPOSITED includes the custom box and chevron.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x020A && !DroppedDown) // WM_MOUSEWHEEL on a closed box: scroll the page, never change the choice
        {
            for (var p = Parent; p != null; p = p.Parent)
                if (p is ScrollableControl && ((ScrollableControl)p).AutoScroll) { SendMessage(p.Handle, m.Msg, m.WParam, m.LParam); break; }
            return;
        }
        if (m.Msg == 0x0014) { m.Result = new IntPtr(1); return; } // WM_ERASEBKGND
        if (m.Msg == 0x000F) // WM_PAINT
        {
            if (m.WParam != IntPtr.Zero) { PaintBox(m.WParam); return; }
            PAINTSTRUCT ps;
            IntPtr hdc = BeginPaint(Handle, out ps);
            try { PaintBox(hdc); }
            finally { EndPaint(Handle, ref ps); }
            return;
        }
        if (m.Msg == 0x0318) { PaintBox(m.WParam); return; } // WM_PRINTCLIENT
        base.WndProc(ref m);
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

// Numbered steps, each followed by its picture (<name><n>.png built into the exe) when there is one.
class StepList : Control
{
    readonly string[] steps;
    readonly Image[] pictures;
    readonly float scale;

    public StepList(string[] steps, string name, float scale)
    {
        this.steps = steps;
        this.scale = scale;
        pictures = new Image[steps.Length];
        for (int i = 0; i < steps.Length; i++)
        {
            var stream = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(name + (i + 1) + ".png");
            if (stream != null) pictures[i] = Image.FromStream(stream); // the stream stays open as long as the image
        }
        DoubleBuffered = true;
        ResizeRedraw = true;
        AccessibleName = string.Join("\n", steps);
    }

    public override Size GetPreferredSize(Size proposed) { return new Size(proposed.Width, Draw(null, proposed.Width)); }

    protected override void OnPaint(PaintEventArgs e) { Draw(e.Graphics, Width); }

    // Measures (g == null) and paints with the same code, so the height always matches what is drawn.
    int Draw(Graphics g, int width)
    {
        int y = 0, gap = (int)(8 * scale);
        for (int i = 0; i < steps.Length; i++)
        {
            var flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            var size = TextRenderer.MeasureText(steps[i], Font, new Size(width, int.MaxValue), flags);
            if (g != null) TextRenderer.DrawText(g, steps[i], Font, new Rectangle(0, y, width, size.Height), ForeColor, flags);
            y += size.Height + gap;
            var p = pictures[i];
            if (p == null) continue;
            int w = Math.Min(width, p.Width), h = p.Height * w / p.Width;
            if (g != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(p, new Rectangle(0, y, w, h));
            }
            y += h + gap;
        }
        return y;
    }
}

// Hours : minutes : seconds, each with an arrow above and below it, like a clock picker.
// Type digits, use the arrow keys (Left/Right pick the box), turn the mouse wheel, or click an arrow; holding it keeps counting.
class TimePicker : Control
{
    public event EventHandler ValueChanged;
    public int Min = 1, Max = 99 * 3600 + 59 * 60 + 59;
    readonly int[] units; // seconds per box, biggest first
    readonly string[] names;
    readonly float scale;
    readonly Timer hold = new Timer();
    int value, box, typed, holdBox, holdStep;

    public TimePicker(bool hours, bool minutes, float scale)
    {
        this.scale = scale;
        var u = new List<int>(); var n = new List<string>();
        if (hours) { u.Add(3600); n.Add("hr"); }
        if (minutes) { u.Add(60); n.Add("min"); }
        u.Add(1); n.Add("sec");
        units = u.ToArray(); names = n.ToArray();
        box = units.Length - 1;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.SpinButton;
        hold.Tick += delegate { hold.Interval = 60; Step(holdBox, holdStep); };
    }

    // Natural size: 56 px per box, 16 px per colon, arrows and labels above and below.
    public static Size Natural(int boxes, float scale)
    {
        return new Size((int)Math.Round((boxes * 56 + (boxes - 1) * 16) * scale), (int)Math.Round(104 * scale));
    }

    public int Value
    {
        get { return value; }
        set
        {
            int v = Math.Max(Min, Math.Min(Max, value));
            if (v == this.value) return;
            this.value = v;
            Text = Spoken();
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    string Spoken()
    {
        var parts = new List<string>();
        for (int i = 0; i < units.Length; i++) parts.Add(Part(i) + " " + names[i]);
        return string.Join(" ", parts.ToArray());
    }

    // The number in one box; the biggest box also holds what doesn't fit below it.
    int Part(int i) { return i == 0 ? value / units[0] : value % units[i - 1] / units[i]; }

    void SetPart(int i, int part)
    {
        if (i > 0) part = Math.Min(part, units[i - 1] / units[i] - 1); // 59 at most below the biggest box
        Value = value + (part - Part(i)) * units[i];
    }

    void Step(int i, int step) { typed = 0; Value = value + step * units[i]; }

    float S(float v) { return v * scale; }
    RectangleF Column(int i) { return new RectangleF(S(i * 72), 0, S(56), Height); }
    RectangleF Up(int i) { var c = Column(i); return new RectangleF(c.X, 0, c.Width, S(22)); }
    RectangleF Box(int i) { var c = Column(i); return new RectangleF(c.X, S(22), c.Width, S(44)); }
    RectangleF Down(int i) { var c = Column(i); return new RectangleF(c.X, S(66), c.Width, S(22)); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Panel);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var big = new Font("Segoe UI Semibold", 17f))
        using (var small = new Font("Segoe UI", 8.5f))
        using (var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        using (var ink = new SolidBrush(Theme.Ink))
        using (var muted = new SolidBrush(Theme.Muted))
        using (var arrow = new Pen(Theme.Muted, S(1.6f)))
        {
            for (int i = 0; i < units.Length; i++)
            {
                var b = Box(i);
                bool picked = Focused && i == box;
                using (var path = Theme.Round(RectangleF.Inflate(b, -0.5f, -0.5f), S(6)))
                using (var fill = new SolidBrush(Theme.Back))
                using (var edge = new Pen(Theme.Line))
                { g.FillPath(fill, path); g.DrawPath(edge, path); }
                if (picked) using (var line = new Pen(Theme.Accent, S(2.5f))) g.DrawLine(line, b.X + S(6), b.Bottom - S(1.5f), b.Right - S(6), b.Bottom - S(1.5f));
                g.DrawString(Part(i).ToString("00"), big, picked ? ink : (Brush)(Focused ? muted : ink), b, center);
                Chevron(g, arrow, Up(i), true);
                Chevron(g, arrow, Down(i), false);
                g.DrawString(names[i], small, muted, new RectangleF(b.X, S(86), b.Width, S(18)), center);
                if (i > 0) g.DrawString(":", big, muted, new RectangleF(b.X - S(16), b.Y, S(16), b.Height - S(4)), center);
            }
        }
    }

    void Chevron(Graphics g, Pen pen, RectangleF r, bool up)
    {
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, w = S(6), h = S(3.5f) * (up ? 1 : -1);
        g.DrawLines(pen, new[] { new PointF(cx - w, cy + h), new PointF(cx, cy - h), new PointF(cx + w, cy + h) });
    }

    protected override bool IsInputKey(Keys key)
    {
        var k = key & Keys.KeyCode;
        return k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Up) Step(box, 1);
        else if (e.KeyCode == Keys.Down) Step(box, -1);
        else if (e.KeyCode == Keys.Left && box > 0) { box--; typed = 0; Invalidate(); }
        else if (e.KeyCode == Keys.Right && box < units.Length - 1) { box++; typed = 0; Invalidate(); }
        else if (e.KeyCode == Keys.Back) { SetPart(box, Part(box) / 10); typed = 0; }
        else { base.OnKeyDown(e); return; }
        e.Handled = true;
    }

    // Digits fill the picked box; after two digits the next box is picked.
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (e.KeyChar < '0' || e.KeyChar > '9') return;
        int d = e.KeyChar - '0';
        SetPart(box, typed == 0 ? d : Part(box) % 10 * 10 + d);
        if (++typed == 2) { typed = 0; if (box < units.Length - 1) box++; }
        Invalidate();
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        for (int i = 0; i < units.Length; i++)
        {
            int step = Up(i).Contains(e.Location) ? 1 : Down(i).Contains(e.Location) ? -1 : 0;
            if (Column(i).Contains(e.Location)) { box = i; typed = 0; Invalidate(); }
            if (step == 0) continue;
            holdBox = i; holdStep = step;
            Step(i, step);
            hold.Interval = 400; // a pause first, so one click is one step
            hold.Start();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e) { hold.Stop(); base.OnMouseUp(e); }
    protected override void OnMouseLeave(EventArgs e) { hold.Stop(); base.OnMouseLeave(e); }
    protected override void OnLostFocus(EventArgs e) { hold.Stop(); typed = 0; Invalidate(); base.OnLostFocus(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        for (int i = 0; i < units.Length; i++)
            if (Column(i).Contains(e.Location)) { Step(i, e.Delta > 0 ? 1 : -1); return; }
        base.OnMouseWheel(e);
    }

    protected override AccessibleObject CreateAccessibilityInstance() { return new Spoken_(this); }

    class Spoken_ : ControlAccessibleObject
    {
        public Spoken_(TimePicker owner) : base(owner) { }
        public override string Value { get { return Owner.Text; } }
    }

    protected override void Dispose(bool disposing) { if (disposing) hold.Dispose(); base.Dispose(disposing); }
}

// Small dark dialogs: close choice, number entry, controller shortcut recording, the turn-off countdown and the first-run guide.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// What the window's X does: keep running in the tray (default) or exit. Returns Ignore (tray), Abort (exit) or Cancel.
class CloseDialog : Form
{
    public static DialogResult Ask(IWin32Window owner, float scale)
    {
        using (var d = new CloseDialog(scale)) return d.ShowDialog(owner);
    }

    CloseDialog(float scale)
    {
        Func<float, int> S = v => (int)Math.Round(v * scale);
        Text = "ScreenOff";
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.Back; ForeColor = Theme.Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        ClientSize = new Size(S(420), S(232));

        Controls.Add(new Label { Text = "Close ScreenOff?", Font = new Font("Segoe UI Semibold", 12f), Bounds = new Rectangle(S(22), S(18), S(376), S(28)) });
        Controls.Add(new Label { Text = "Minimize to tray: ScreenOff keeps running in the hidden icons by the clock, so your shortcuts and triggers keep working.\n\n" +
            "Exit: ScreenOff stops. If the laptop screen is off, it turns back on.",
            ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9.5f), Bounds = new Rectangle(S(22), S(52), S(376), S(100)) });
        Controls.Add(new Label { Text = "To stop this question, use Settings > Behavior.", ForeColor = Theme.Muted,
            Font = new Font("Segoe UI", 8.5f), Bounds = new Rectangle(S(22), S(150), S(376), S(20)), AutoEllipsis = true });

        var tray = new PillButton { Text = "Minimize to tray", AccessibleName = "Minimize to tray", Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(166), S(180), S(150), S(38)) };
        var exit = new PillButton { Text = "Exit", AccessibleName = "Exit ScreenOff", Secondary = true, Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(322), S(180), S(80), S(38)) };
        tray.DialogResult = DialogResult.Ignore;
        exit.DialogResult = DialogResult.Abort;
        Controls.Add(tray); Controls.Add(exit);
        AcceptButton = tray;
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; e.Handled = true; } };
        Shown += delegate { tray.Focus(); };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = Theme.Dark ? 1 : 0, caption = ColorTranslator.ToWin32(Theme.Back);
        MainWindow.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        MainWindow.DwmSetWindowAttribute(Handle, 35, ref caption, 4);
    }
}

// Small dark dialog that asks for one or more whole numbers within limits. Returns null on Cancel.
class NumberDialog : Form
{
    readonly TextBox[] boxes;
    readonly int[] min, max;
    readonly string[] names;
    readonly Label error = new Label();
    public int[] Values;

    public static int[] Ask(IWin32Window owner, float scale, string title, string help, string[] names, int[] values, int[] min, int[] max)
    {
        using (var d = new NumberDialog(scale, title, help, names, values, min, max))
            return d.ShowDialog(owner) == DialogResult.OK ? d.Values : null;
    }

    NumberDialog(float scale, string title, string help, string[] names, int[] values, int[] min, int[] max)
    {
        this.names = names; this.min = min; this.max = max;
        Func<float, int> S = v => (int)Math.Round(v * scale);
        Text = title;
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.Back; ForeColor = Theme.Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(S(360), S(180));

        Controls.Add(new Label { Text = help, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9f), Bounds = new Rectangle(S(20), S(16), S(320), S(20)) });
        boxes = new TextBox[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            int x = S(20 + i * 166);
            Controls.Add(new Label { Text = names[i] + " (" + min[i] + "-" + max[i] + ")", Bounds = new Rectangle(x, S(46), S(154), S(22)) });
            boxes[i] = new TextBox { Text = values[i].ToString(), BackColor = Theme.Panel, ForeColor = Theme.Ink,
                BorderStyle = BorderStyle.FixedSingle, MaxLength = 4, AccessibleName = names[i], Bounds = new Rectangle(x, S(70), S(150), S(28)) };
            boxes[i].KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
            Controls.Add(boxes[i]);
        }
        error.ForeColor = Theme.Warn; error.Font = new Font("Segoe UI", 9f);
        error.Bounds = new Rectangle(S(20), S(104), S(320), S(20));
        Controls.Add(error);

        var ok = new PillButton { Text = "Save", AccessibleName = "Save", Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(156), S(128), S(90), S(38)) };
        var cancel = new PillButton { Text = "Cancel", AccessibleName = "Cancel", Secondary = true, Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(252), S(128), S(90), S(38)) };
        ok.Click += delegate { Save(); };
        cancel.DialogResult = DialogResult.Cancel;
        Controls.Add(ok); Controls.Add(cancel);
        AcceptButton = ok; CancelButton = cancel;
    }

    void Save()
    {
        var v = new int[boxes.Length];
        for (int i = 0; i < boxes.Length; i++)
            if (!int.TryParse(boxes[i].Text, out v[i]) || v[i] < min[i] || v[i] > max[i])
            {
                error.Text = names[i] + " must be between " + min[i] + " and " + max[i] + ".";
                boxes[i].Focus(); boxes[i].SelectAll();
                return;
            }
        Values = v;
        DialogResult = DialogResult.OK;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = Theme.Dark ? 1 : 0, caption = ColorTranslator.ToWin32(Theme.Back);
        MainWindow.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        MainWindow.DwmSetWindowAttribute(Handle, 35, ref caption, 4);
    }
}

// Records a controller shortcut. Shows a controller with the buttons as you press them;
// buttons that have no place on the picture (other controllers' numbered buttons) are listed below it.
class PadDialog : Form
{
    readonly PadPicture picture;
    readonly Label pressed = new Label(), hint = new Label();
    readonly App app;
    long recorded;
    public long Combo;

    public static long Ask(IWin32Window owner, float scale, App app)
    {
        using (var d = new PadDialog(scale, app)) return d.ShowDialog(owner) == DialogResult.OK ? d.Combo : 0;
    }

    PadDialog(float scale, App app)
    {
        this.app = app;
        Func<float, int> S = v => (int)Math.Round(v * scale);
        Text = "Controller shortcut";
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.Back; ForeColor = Theme.Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(S(460), S(392));

        Controls.Add(new Label { Text = "Press your new shortcut", Font = new Font("Segoe UI Semibold", 12f), Bounds = new Rectangle(S(22), S(16), S(416), S(28)) });
        Controls.Add(new Label { Text = "Hold 1 to 3 buttons, press one more (or push a stick), then let go. 3 or 4 buttons won't clash with games. Any controller works.",
            ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9.5f), Bounds = new Rectangle(S(22), S(46), S(416), S(40)) });
        picture = new PadPicture { Bounds = new Rectangle(S(20), S(92), S(420), S(200)), AccessibleName = "Controller" };
        Controls.Add(picture);
        pressed.Font = new Font("Segoe UI Semibold", 10f);
        pressed.TextAlign = ContentAlignment.MiddleCenter;
        pressed.Bounds = new Rectangle(S(22), S(296), S(416), S(26));
        pressed.AutoEllipsis = true;
        Controls.Add(pressed);
        hint.Font = new Font("Segoe UI", 9f);
        hint.TextAlign = ContentAlignment.MiddleCenter;
        hint.Bounds = new Rectangle(S(22), S(320), S(416), S(20));
        Controls.Add(hint);
        var cancel = new PillButton { Text = "Cancel", AccessibleName = "Cancel", Secondary = true, Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(358), S(342), S(84), S(38)) };
        cancel.DialogResult = DialogResult.Cancel;
        Controls.Add(cancel);
        CancelButton = cancel;
        ShowHeld(0);
        app.PadCapture = Held; // the app's 50 ms controller poll feeds this while the dialog is open
    }

    void Held(long held)
    {
        if (held != 0) { recorded |= held; ShowHeld(held); return; }
        if (recorded == 0) return;
        long combo = Pad.Clean(recorded);
        recorded = 0;
        if (!Pad.Valid(combo)) { ShowHeld(0); hint.Text = "Use 2 or more buttons. Try again."; hint.ForeColor = Theme.Warn; return; }
        Combo = combo;
        DialogResult = DialogResult.OK;
    }

    void ShowHeld(long live)
    {
        picture.Live = live; picture.Recorded = recorded; picture.Invalidate();
        long shown = Pad.Clean(recorded);
        pressed.Text = shown == 0 ? "Waiting for a button..." : Pad.Text(shown);
        pressed.ForeColor = shown == 0 ? Theme.Muted : Theme.Ink;
        hint.Text = shown == 0 ? "Current: " + Pad.Text(Settings.PadCombo) : "Let go to save";
        hint.ForeColor = Theme.Muted;
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { app.PadCapture = null; base.OnFormClosed(e); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = Theme.Dark ? 1 : 0, caption = ColorTranslator.ToWin32(Theme.Back);
        MainWindow.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        MainWindow.DwmSetWindowAttribute(Handle, 35, ref caption, 4);
    }
}

// A controller drawn in a 420x200 box. Pressed buttons light up in the accent colour.
class PadPicture : Control
{
    public long Live, Recorded;

    public PadPicture() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float k = Width / 420f;
        g.ScaleTransform(k, k);
        // Body: a top bar and two grips. Outlines first, fills over them, so only the outer edge shows.
        var parts = new[] { new RectangleF(70, 40, 280, 100), new RectangleF(58, 58, 116, 136), new RectangleF(246, 58, 116, 136) };
        using (var edge = new Pen(Theme.Line, 4f))
            foreach (var r in parts) using (var p = Shape(r)) g.DrawPath(edge, p);
        using (var body = new SolidBrush(Theme.Panel))
            foreach (var r in parts) using (var p = Shape(r)) g.FillPath(body, p);
        // Triggers and bumpers.
        Key(g, Pad.LT, 0, RoundRect(92, 4, 56, 16, 6), "LT");
        Key(g, Pad.RT, 0, RoundRect(272, 4, 56, 16, 6), "RT");
        Key(g, 0x100, 0, RoundRect(82, 24, 76, 14, 6), "LB");
        Key(g, 0x200, 0, RoundRect(262, 24, 76, 14, 6), "RB");
        // Sticks (pressing them in counts as LS / RS).
        Key(g, 0x40, 0, Circle(120, 88, 22), "LS");
        Key(g, 0x80, 0, Circle(250, 140, 22), "RS");
        // Arrows around each stick light when it is pushed that way.
        for (int d = 0; d < 4; d++)
        {
            Key(g, 1L << (Pad.LeftStick + d), 0, Arrow(120, 88, d), "");
            Key(g, 1L << (Pad.RightStick + d), 0, Arrow(250, 140, d), "");
        }
        // View and Menu.
        Key(g, 0x20, 0, Circle(182, 84, 9), "");
        Key(g, 0x10, 0, Circle(238, 84, 9), "");
        // D-pad: XInput's and other controllers' D-pads light the same arrows.
        Key(g, 0x1, 1L << 48, RoundRect(162, 116, 16, 18, 3), "");
        Key(g, 0x2, 1L << 49, RoundRect(162, 150, 16, 18, 3), "");
        Key(g, 0x4, 1L << 50, RoundRect(144, 134, 18, 16, 3), "");
        Key(g, 0x8, 1L << 51, RoundRect(178, 134, 18, 16, 3), "");
        // Face buttons.
        Key(g, 0x1000, 0, Circle(300, 108, 12), "A");
        Key(g, 0x2000, 0, Circle(324, 86, 12), "B");
        Key(g, 0x4000, 0, Circle(276, 86, 12), "X");
        Key(g, 0x8000, 0, Circle(300, 64, 12), "Y");
    }

    void Key(Graphics g, long bit, long alt, GraphicsPath shape, string label)
    {
        bool live = ((Live & bit) | (Live & alt)) != 0, kept = ((Recorded & bit) | (Recorded & alt)) != 0;
        Color fill = live ? Theme.Accent : kept ? Theme.Mix(Theme.Panel, Theme.Accent, 0.45f) : Theme.Mix(Theme.Panel, Theme.Ink, 0.10f);
        using (shape)
        using (var b = new SolidBrush(fill))
        using (var p = new Pen(live || kept ? Theme.Accent : Theme.Line, 1.5f))
        {
            g.FillPath(b, shape);
            g.DrawPath(p, shape);
            if (label == "") return;
            using (var f = new Font("Segoe UI Semibold", 8f))
            using (var t = new SolidBrush(live ? Theme.OnAccent : Theme.Ink))
            {
                var r = shape.GetBounds();
                var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(label, f, t, r, fmt);
            }
        }
    }

    static GraphicsPath Shape(RectangleF r)
    {
        if (r.Height > 120) { var p = new GraphicsPath(); p.AddEllipse(r); return p; }
        return RoundRect(r.X, r.Y, r.Width, r.Height, 40);
    }

    // A small triangle just outside a stick, pointing up, down, left or right (0-3).
    static GraphicsPath Arrow(float cx, float cy, int dir)
    {
        float[] dx = { 0, 0, -1, 1 }, dy = { -1, 1, 0, 0 };
        float tipX = cx + dx[dir] * 36, tipY = cy + dy[dir] * 36, baseX = cx + dx[dir] * 28, baseY = cy + dy[dir] * 28;
        var p = new GraphicsPath();
        p.AddPolygon(new[] { new PointF(tipX, tipY), new PointF(baseX + dy[dir] * 6, baseY + dx[dir] * 6), new PointF(baseX - dy[dir] * 6, baseY - dx[dir] * 6) });
        return p;
    }

    static GraphicsPath Circle(float cx, float cy, float r) { var p = new GraphicsPath(); p.AddEllipse(cx - r, cy - r, 2 * r, 2 * r); return p; }

    static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        p.AddArc(x, y, 2 * r, 2 * r, 180, 90);
        p.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
        p.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90);
        p.AddArc(x, y + h - 2 * r, 2 * r, 2 * r, 90, 90);
        p.CloseFigure();
        return p;
    }
}

// Bottom-right warning before the screen turns off (shortcut or a listed app): 10 s, unless Cancel or the shortcut is pressed.
// Never takes focus, so a game starting full screen keeps it.
class Countdown : Form
{
    readonly Timer timer = new Timer { Interval = 1000 };
    readonly Label line = new Label();
    readonly Action done, cancelled;
    int left;
    bool finished;

    public Countdown(string title, int seconds, Action done, Action cancelled)
    {
        this.done = done; this.cancelled = cancelled; left = seconds;
        float scale; using (var g = CreateGraphics()) scale = g.DpiX / 96f;
        Func<float, int> S = v => (int)Math.Round(v * scale);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false; TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Panel; ForeColor = Theme.Ink;
        Font = new Font("Segoe UI", 10f);
        ClientSize = new Size(S(360), S(128));
        var area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - S(16), area.Bottom - Height - S(16));

        Controls.Add(new Label { Text = title, Font = new Font("Segoe UI Semibold", 11f), AutoEllipsis = true, Bounds = new Rectangle(S(18), S(14), S(324), S(26)) });
        line.ForeColor = Theme.Muted; line.Font = new Font("Segoe UI", 9.5f);
        line.Bounds = new Rectangle(S(18), S(42), S(324), S(22));
        Controls.Add(line);
        var cancel = new PillButton { Text = "Cancel", AccessibleName = "Cancel turning the screen off", Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(124), S(76), S(100), S(38)) };
        var now = new PillButton { Text = "Turn off now", AccessibleName = "Turn the screen off now", Secondary = true, Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(230), S(76), S(112), S(38)) };
        cancel.Click += delegate { Close(); };
        now.Click += delegate { Finish(); };
        Controls.Add(cancel); Controls.Add(now);
        Tick();
        timer.Tick += delegate { left--; if (left <= 0) Finish(); else Tick(); };
        timer.Start();
    }

    void Tick() { line.Text = "Screen off in " + left + " s. Press your shortcut again to cancel."; }

    void Finish() { finished = true; Close(); done(); }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x8; return p; } // WS_EX_NOACTIVATE | TOOLWINDOW | TOPMOST
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using (var pen = new Pen(Theme.Line)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Dispose();
        if (!finished) cancelled();
        base.OnFormClosed(e);
    }
}

// Shown once after setup: the steps to get ScreenOff into Steam, with a button that opens that setting.
class GuideDialog : Form
{
    public static DialogResult Ask(IWin32Window owner, float scale)
    {
        using (var d = new GuideDialog(scale)) return d.ShowDialog(owner);
    }

    GuideDialog(float scale)
    {
        Func<float, int> S = v => (int)Math.Round(v * scale);
        Text = "Welcome to ScreenOff";
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.Back; ForeColor = Theme.Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;

        var title = new Label { Text = "Add ScreenOff to Steam", Font = new Font("Segoe UI Semibold", 12f) };
        var intro = new Label { Text = "In your Steam library, ScreenOff opens from Big Picture mode and while a game streams, with a controller.",
            ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9.5f) };
        var steps = new Label { Font = new Font("Segoe UI", 9.5f), Text =
            "1.  Open Settings and go to \"Add to Steam library\".\n"
            + "2.  Click Add next to ScreenOff. Your Steam library opens.\n"
            + "3.  In Steam: Add a Game (bottom left) > Add a Non-Steam Game > Browse...\n"
            + "4.  Press Ctrl+V, click Open, then Add Selected Programs.\n\n"
            + "Optional: add the Screen off/on tile the same way. It switches the screen without opening a window." };
        int y = S(18), w = S(416);
        foreach (var l in new[] { title, intro, steps })
        {
            // Each block sizes itself to its wrapped text, so nothing is cut off at any display scale.
            l.AutoSize = true; l.MaximumSize = new Size(w, 0); l.Location = new Point(S(22), y);
            Controls.Add(l);
            y += l.Height + S(12);
        }
        var go = new PillButton { Text = "Take me there", AccessibleName = "Open the Add to Steam library setting", Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(222), y + S(4), S(130), S(38)) };
        var later = new PillButton { Text = "Not now", AccessibleName = "Not now", Secondary = true, Font = new Font("Segoe UI Semibold", 9.5f), Bounds = new Rectangle(S(358), y + S(4), S(80), S(38)) };
        go.DialogResult = DialogResult.OK;
        later.DialogResult = DialogResult.Cancel;
        Controls.Add(go); Controls.Add(later);
        AcceptButton = go; CancelButton = later;
        ClientSize = new Size(S(460), y + S(56));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = Theme.Dark ? 1 : 0, caption = ColorTranslator.ToWin32(Theme.Back);
        MainWindow.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        MainWindow.DwmSetWindowAttribute(Handle, 35, ref caption, 4);
    }
}

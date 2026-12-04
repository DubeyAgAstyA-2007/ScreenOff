// The ScreenOff window, laid out like Windows 11 Settings: side menu with Home and Settings pages.
// Closing it only hides it; ScreenOff keeps running in the tray.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Theme
{
    public static readonly Color Back = Color.FromArgb(24, 25, 30), Panel = Color.FromArgb(34, 36, 43),
        Line = Color.FromArgb(50, 53, 63), Ink = Color.FromArgb(243, 243, 245), Muted = Color.FromArgb(168, 172, 184),
        Lit = Color.FromArgb(120, 170, 255), Good = Color.FromArgb(120, 220, 160), Warn = Color.FromArgb(255, 170, 110),
        Night = Color.FromArgb(10, 11, 16);

    public static Color Accent { get { return Color.FromArgb(255, Color.FromArgb(Settings.Accent)); } }
    public static Color AccentHover { get { return Mix(Accent, Color.White, 0.25f); } }

    public static Color Mix(Color a, Color b, float t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

class MainWindow : Form
{
    static readonly int[,] Resolutions = { { 0, 0 }, { 3840, 2160 }, { 2560, 1440 }, { 1920, 1080 }, { 1280, 720 }, { 2400, 1080 } };
    static readonly string[] ResolutionNames = { "Same as laptop", "3840 × 2160 (4K)", "2560 × 1440", "1920 × 1080", "1280 × 720", "2400 × 1080 (phone)" };
    static readonly int[] Rates = { 0, 60, 90, 120, 144 };
    static readonly string[] RateNames = { "Same as laptop", "60 Hz", "90 Hz", "120 Hz", "144 Hz" };
    static readonly int[] Accents = { 0xFFD65A, 0x60CDFF, 0x6CCB9F, 0xFF8FB1, 0xB9A2FF };
    static readonly string[] AccentNames = { "Moon yellow", "Sky blue", "Mint", "Pink", "Lavender" };

    readonly float scale;
    readonly App app;
    bool isOff, loading, capturing;

    readonly Label status = new Label(), hint = new Label(), modeNote = new Label(), crashNote = new Label(), footer = new Label();
    readonly Label shortcutNote = new Label(), driverState = new Label();
    readonly PillButton toggle = new PillButton();
    readonly PillButton setupDownload = Button("Download and install", false), setupBrowse = Button("Browse...", true);
    readonly PillButton download = Button("Download", false), browse = Button("Browse...", true), delete = Button("Delete", true);
    readonly PillButton change = Button("", true), reset = Button("Default", true);
    readonly StateArt art = new StateArt();
    readonly DarkCombo resolution = new DarkCombo(), rate = new DarkCombo();
    readonly ToggleSwitch startup = new ToggleSwitch(), crash = new ToggleSwitch();
    readonly Panel home = new Panel(), settings = new Panel();
    Card setup;
    Label setupTitle;

    const string ShortcutHelp = "Once: screen off. Twice quickly: on.";

    int S(float v) { return (int)Math.Round(v * scale); }
    void Put(Control parent, Control c, float x, float y, float w, float h) { c.SetBounds(S(x), S(y), S(w), S(h)); parent.Controls.Add(c); }

    static PillButton Button(string text, bool secondary)
    {
        return new PillButton { Text = text, AccessibleName = text, Secondary = secondary, Font = new Font("Segoe UI Semibold", 9.5f) };
    }

    public MainWindow(App app)
    {
        this.app = app;
        SuspendLayout();
        Text = "ScreenOff";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.Back;
        ForeColor = Theme.Ink;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None; // scaled by hand: fonts are in points, sizes go through S()
        KeyPreview = true;
        using (var g = CreateGraphics()) scale = g.DpiX / 96f;
        ClientSize = new Size(S(632), S(640));

        // Side menu
        var homeNav = new NavItem { Text = "Home", Checked = true };
        var settingsNav = new NavItem { Text = "Settings" };
        Put(this, homeNav, 12, 20, 128, 38);
        Put(this, settingsNav, 12, 62, 128, 38);
        Put(this, home, 152, 0, 480, 640);
        Put(this, settings, 152, 0, 480, 640);
        settings.Visible = false;
        homeNav.CheckedChanged += delegate { if (homeNav.Checked) ShowPage(false); };
        settingsNav.CheckedChanged += delegate { if (settingsNav.Checked) ShowPage(true); };

        // ---- Home ----
        var hero = AddCard(home, 20, 120);
        Put(hero, art, 20, 30, 68, 54);
        status.Font = new Font("Segoe UI Semibold", 15f);
        status.BackColor = hint.BackColor = Theme.Panel;
        Put(hero, status, 104, 24, 170, 34);
        hint.ForeColor = Theme.Muted;
        hint.Font = new Font("Segoe UI", 9.5f);
        Put(hero, hint, 104, 58, 170, 44);
        toggle.Click += delegate { app.ToggleFromWindow(); };
        Put(hero, toggle, 276, 36, 140, 48);

        Section(home, "Remote play display", 160);
        var display = AddCard(home, 188, 136, 68);
        modeNote.Text = "Used while the laptop screen is off";
        Row(display, 0, "Resolution", modeNote, resolution);
        Row(display, 68, "Refresh rate", null, rate);
        resolution.Items.AddRange(ResolutionNames);
        rate.Items.AddRange(RateNames);
        resolution.AccessibleName = "Resolution";
        rate.AccessibleName = "Refresh rate";
        resolution.SelectedIndex = Math.Max(0, IndexOfResolution(Settings.Width, Settings.Height));
        rate.SelectedIndex = Math.Max(0, Array.IndexOf(Rates, Settings.Hz));
        resolution.SelectedIndexChanged += delegate { ModeChanged(); };
        rate.SelectedIndexChanged += delegate { ModeChanged(); };

        // First-run setup: only shown while the driver is missing.
        setup = AddCard(home, 348, 136);
        setupTitle = Text_(setup, "Set up the virtual display driver", 18, 16, 396, 24, Theme.Ink, 10f);
        Text_(setup, "Without it the screen is only covered in black. Installs SudoVDA " + Driver.PinnedVersion + ".", 18, 42, 396, 38, Theme.Muted, 9f);
        Put(setup, setupDownload, 14, 84, 190, 40);
        Put(setup, setupBrowse, 208, 84, 120, 40);

        footer.ForeColor = Theme.Muted;
        footer.Font = new Font("Segoe UI", 9f);
        Put(home, footer, 24, 608, 432, 22);

        // ---- Settings ----
        Section(settings, "Shortcut", 16);
        var keys = AddCard(settings, 44, 68);
        shortcutNote.Text = ShortcutHelp;
        Row(keys, 0, "Screen off / on", shortcutNote, null);
        Put(keys, change, 238, 14, 106, 40);
        Put(keys, reset, 344, 14, 78, 40);
        change.Click += delegate { CaptureKeys(!capturing); };
        reset.Click += delegate { CaptureKeys(false); Apply(Hotkey.DefaultMods, Hotkey.DefaultKey); };

        Section(settings, "Behavior", 126);
        var behavior = AddCard(settings, 154, 136, 68);
        var startNote = new Label { Text = "Opens in the tray when you sign in" };
        Row(behavior, 0, "Start with Windows", startNote, startup);
        Row(behavior, 68, "Crash protection", crashNote, crash);
        startup.AccessibleName = "Start with Windows";
        crash.AccessibleName = "Crash protection";
        startup.CheckedChanged += delegate { if (!loading) AutoStart.Set(startup.Checked); RefreshStatus(); };
        crash.CheckedChanged += delegate { if (!loading) CrashChanged(); };

        Section(settings, "Appearance", 304);
        var look = AddCard(settings, 332, 68);
        Row(look, 0, "Accent color", null, null);
        for (int i = 0; i < Accents.Length; i++)
        {
            var sw = new Swatch(Color.FromArgb(255, Color.FromArgb(Accents[i])), AccentNames[i]);
            sw.Checked = Accents[i] == Settings.Accent;
            int value = Accents[i];
            sw.CheckedChanged += delegate { if (sw.Checked) { Settings.Accent = value; Settings.Save(); Invalidate(true); } };
            Put(look, sw, 236 + i * 36, 20, 28, 28);
        }

        Section(settings, "Virtual display driver", 414);
        var card = AddCard(settings, 442, 184);
        driverState.BackColor = Theme.Panel;
        Put(card, driverState, 18, 14, 396, 24);
        Put(card, download, 14, 44, 140, 40);
        Put(card, browse, 158, 44, 120, 40);
        Put(card, delete, 282, 44, 100, 40);
        Text_(card, "Browse: pick SudoVDA.inf (or a .zip) that sits with SudoVDA.dll, sudovda.cat, sudovda.cer and nefconc.exe. "
            + "Known good: " + Driver.PinnedVersion + ". Other versions ship inside Apollo releases and are untested.", 18, 92, 396, 56, Theme.Muted, 9f);
        var link = new LinkLabel { Text = "Open Apollo releases", AutoSize = false, BackColor = Theme.Panel, Font = new Font("Segoe UI", 9f), LinkColor = Theme.Lit, ActiveLinkColor = Theme.Ink };
        link.LinkClicked += delegate { Process.Start("https://github.com/ClassicOldSong/Apollo/releases"); };
        Put(card, link, 18, 152, 200, 22);

        setupDownload.Click += delegate { InstallDownload(); };
        download.Click += delegate { InstallDownload(); };
        setupBrowse.Click += delegate { InstallBrowse(); };
        browse.Click += delegate { InstallBrowse(); };
        delete.Click += delegate { DeleteDriver(); };

        ResumeLayout(false);
        SetState(false);
    }

    void ShowPage(bool showSettings)
    {
        CaptureKeys(false);
        settings.Visible = showSettings;
        home.Visible = !showSettings;
        RefreshStatus();
    }

    // ---------- shortcut ----------
    void CaptureKeys(bool on)
    {
        if (on == capturing) return;
        capturing = on;
        app.PauseHotkey(on);
        shortcutNote.Text = on ? "Press the new keys. Esc cancels." : ShortcutHelp;
        shortcutNote.ForeColor = Theme.Muted;
        change.Text = on ? "Cancel" : App.HotkeyText;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!capturing) return base.ProcessCmdKey(ref msg, keyData);
        var key = keyData & Keys.KeyCode;
        if (key == Keys.Escape) { CaptureKeys(false); return true; }
        if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu) return true; // wait for the main key
        int mods = ((keyData & Keys.Alt) != 0 ? 1 : 0) | ((keyData & Keys.Control) != 0 ? 2 : 0) | ((keyData & Keys.Shift) != 0 ? 4 : 0);
        if (!Hotkey.Valid(mods, (int)key)) { shortcutNote.Text = "Include Ctrl or Alt (or use F1-F24)."; shortcutNote.ForeColor = Theme.Warn; return true; }
        CaptureKeys(false);
        Apply(mods, (int)key);
        return true;
    }

    void Apply(int mods, int key)
    {
        bool ok = app.SetHotkey(mods, key);
        SetState(isOff);
        shortcutNote.Text = ok ? ShortcutHelp : Hotkey.Text(mods, key) + " is taken by another app.";
        shortcutNote.ForeColor = ok ? Theme.Muted : Theme.Warn;
    }

    protected override void OnDeactivate(EventArgs e) { CaptureKeys(false); base.OnDeactivate(e); }

    // ---------- driver ----------
    void InstallDownload()
    {
        if (App.Confirm("Download and install the SudoVDA " + Driver.PinnedVersion + " display driver?\n\n"
            + "Windows will ask for administrator rights. The driver's own certificate (sudovda@su.mk) is added to "
            + "Windows' trusted certificates, so your PC will trust software signed with it."))
            RunDriver("/driver install");
    }

    void InstallBrowse()
    {
        using (var dialog = new OpenFileDialog { Title = "Pick SudoVDA.inf or a driver .zip", Filter = "SudoVDA driver (*.inf;*.zip)|*.inf;*.zip" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var cert = Driver.Certificate(dialog.FileName);
                if (App.Confirm("Install the driver from:\n" + dialog.FileName + "\n\nIts certificate (" + cert.Subject
                    + ") will be trusted by Windows, and the nefconc.exe next to it runs as administrator. "
                    + "Only continue if you trust where these files came from."))
                    RunDriver("/driver install \"" + dialog.FileName + "\" " + cert.Thumbprint);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "ScreenOff", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    void DeleteDriver()
    {
        if (App.Confirm("Delete the SudoVDA driver and stop trusting its certificate?\n\n"
            + "ScreenOff will only be able to cover the screen in black, and Apollo's virtual display stops working too."))
            RunDriver("/driver delete");
    }

    void RunDriver(string arguments)
    {
        if (app.IsOff)
        {
            if (!App.Confirm("This turns the laptop screen back ON first. Continue?")) return;
            app.TurnOn();
        }
        app.DriverBusy = true;
        VirtualDisplay.Close();
        RefreshStatus();
        try
        {
            var p = Process.Start(new ProcessStartInfo(Application.ExecutablePath, arguments) { Verb = "runas", UseShellExecute = true });
            p.SynchronizingObject = this; // Exited arrives on the UI thread
            p.Exited += delegate { app.DriverBusy = false; RefreshStatus(); };
            p.EnableRaisingEvents = true; // set last, so a process that already exited still reports
        }
        catch { app.DriverBusy = false; RefreshStatus(); } // administrator prompt declined
    }

    Label Text_(Control parent, string text, float x, float y, float w, float h, Color color, float size)
    {
        var l = new Label { Text = text, BackColor = Theme.Panel, ForeColor = color, Font = new Font("Segoe UI", size) };
        Put(parent, l, x, y, w, h);
        return l;
    }

    Card AddCard(Control page, float y, float height, params int[] dividers)
    {
        var c = new Card { Radius = S(8), Dividers = Array.ConvertAll(dividers, d => S(d)) };
        Put(page, c, 24, y, 432, height);
        return c;
    }

    void Section(Control page, string text, float y)
    {
        var l = new Label { Text = text, Font = new Font("Segoe UI Semibold", 10f), ForeColor = Theme.Ink };
        Put(page, l, 26, y, 300, 24);
    }

    // One setting row: title (+ optional description) on the left, control on the right.
    void Row(Card card, float y, string title, Label description, Control control)
    {
        var t = new Label { Text = title, BackColor = Theme.Panel, ForeColor = Theme.Ink };
        Put(card, t, 18, y + (description == null ? 22 : 13), 200, 24);
        if (description != null)
        {
            description.BackColor = Theme.Panel;
            description.ForeColor = Theme.Muted;
            description.Font = new Font("Segoe UI", 9f);
            Put(card, description, 18, y + 37, control is ToggleSwitch ? 330 : control == null ? 216 : 214, 20);
        }
        if (control is DarkCombo) Put(card, control, 236, y + 20, 178, 28);
        else if (control is ToggleSwitch) Put(card, control, 362, y + 22, 52, 26);
    }

    static int IndexOfResolution(int w, int h)
    {
        for (int i = 0; i < Resolutions.GetLength(0); i++)
            if (Resolutions[i, 0] == w && Resolutions[i, 1] == h) return i;
        return -1;
    }

    void ModeChanged()
    {
        if (loading) return;
        Settings.Width = Resolutions[resolution.SelectedIndex, 0];
        Settings.Height = Resolutions[resolution.SelectedIndex, 1];
        Settings.Hz = Rates[rate.SelectedIndex];
        Settings.Save();
        if (!isOff) modeNote.Text = "Used while the laptop screen is off";
        else modeNote.Text = app.ApplyMode() ? "Applied" : "Applies next time the screen turns off";
    }

    void CrashChanged()
    {
        // Needs admin: Windows asks first. If you say no, the switch flips back.
        bool ok = false;
        try
        {
            var p = Process.Start(new ProcessStartInfo("reg.exe",
                @"add HKLM\SOFTWARE\SudoMaker\SudoVDA /v watchdog /t REG_DWORD /d " + (crash.Checked ? 0 : 3) + " /f")
            { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
            p.WaitForExit();
            ok = p.ExitCode == 0;
        }
        catch { } // UAC declined
        if (!ok) { loading = true; crash.Checked = !crash.Checked; loading = false; }
        RefreshStatus();
    }

    public void SetState(bool off)
    {
        isOff = off;
        status.Text = off ? "Screen is off" : "Screen is on";
        hint.Text = off ? "Press " + App.HotkeyText + " twice to turn it back on." : "Or press " + App.HotkeyText + ".";
        if (!capturing) change.Text = App.HotkeyText;
        toggle.Text = off ? "Turn on" : "Turn off";
        toggle.AccessibleName = off ? "Turn laptop screen on" : "Turn laptop screen off";
        art.Off = off;
        if (!off) modeNote.Text = "Used while the laptop screen is off";
        RefreshStatus();
    }

    void RefreshStatus()
    {
        loading = true;
        startup.Checked = AutoStart.Enabled;
        object reg = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\SudoMaker\SudoVDA", "watchdog", null);
        bool wanted = reg is int && (int)reg == 0;
        int? live = app.DriverBusy ? null : VirtualDisplay.LiveWatchdog(); // don't reopen a driver being replaced
        crash.Checked = wanted;
        if (live == null) crashNote.Text = "Virtual display driver not found";
        else if (wanted == (live == 0)) crashNote.Text = "Keeps the screen off if ScreenOff crashes";
        else crashNote.Text = "Restart your PC to apply";
        crashNote.ForeColor = live != null && wanted != (live == 0) ? Theme.Warn : Theme.Muted;
        loading = false;

        string version, inf;
        bool installed = Driver.Installed(out version, out inf);
        driverState.Text = app.DriverBusy ? "Working..."
            : !installed ? "Not installed"
            : "Installed: SudoVDA " + version + (version == Driver.PinnedVersion ? " (known good)" : " (untested)");
        setup.Visible = !installed;
        download.Enabled = browse.Enabled = setupDownload.Enabled = setupBrowse.Enabled = !app.DriverBusy;
        delete.Enabled = installed && !app.DriverBusy;

        footer.Text = live == null ? "Virtual display driver not ready: the screen is covered in black instead"
                                   : "Virtual display driver ready";
    }

    public void Reveal()
    {
        RefreshStatus();
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1, caption = ColorTranslator.ToWin32(Theme.Back);
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);    // dark title bar
        DwmSetWindowAttribute(Handle, 35, ref caption, 4); // title bar matches the window (Windows 11)
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}

// Shortcut in the Startup folder, launched with /boot so sign-in always starts on the laptop screen.
static class AutoStart
{
    static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Start Menu\Programs\Startup"); } }
    static string Link { get { return Path.Combine(Folder, "ScreenOff.lnk"); } }

    public static bool Enabled { get { return File.Exists(Link); } }

    public static void Set(bool on)
    {
        try
        {
            if (!on) { File.Delete(Link); return; }
            Directory.CreateDirectory(Folder);
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object lnk = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { Link });
            var t = lnk.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { Application.ExecutablePath });
            t.InvokeMember("Arguments", BindingFlags.SetProperty, null, lnk, new object[] { "/boot" });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(Application.ExecutablePath) });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
        }
        catch { } // the switch shows the real state on the next refresh
    }
}

// Rounded card with optional hairline dividers between rows.
class Card : Panel
{
    public int Radius = 8;
    public int[] Dividers = new int[0];

    public Card()
    {
        DoubleBuffered = true;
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
    public bool Secondary;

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
        var r = new RectangleF(4 + inset, 4 + inset, Width - 9 - inset * 2, Height - 9 - inset * 2);
        using (var path = Theme.Round(r, r.Height / 2))
        using (var b = new SolidBrush(!Enabled ? Theme.Line
                   : Secondary ? (hover ? Theme.Mix(Theme.Line, Theme.Ink, 0.12f) : Theme.Line)
                   : hover ? Theme.AccentHover : Theme.Accent))
            g.FillPath(b, path);
        if (Focused && ShowFocusCues)
            using (var focus = Theme.Round(new RectangleF(1, 1, Width - 3, Height - 3), (Height - 3) / 2f))
            using (var pen = new Pen(Theme.Ink, 2)) g.DrawPath(pen, focus);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? Theme.Muted : Secondary ? Theme.Ink : Theme.Night,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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
            using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, path);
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
        float h = Height - 6, w = Math.Min(Width - 6, h * 2f);
        var track = new RectangleF(Width - w - 3, 3, w, h);
        using (var path = Theme.Round(track, h / 2))
        {
            if (Checked) using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
            else using (var pen = new Pen(Theme.Muted, 1.5f)) g.DrawPath(pen, path);
        }
        float k = h * 0.56f, kx = Checked ? track.Right - k - (h - k) / 2 : track.X + (h - k) / 2;
        using (var b = new SolidBrush(Checked ? Theme.Night : Theme.Ink)) g.FillEllipse(b, kx, track.Y + (h - k) / 2, k, k);
        if (Focused && ShowFocusCues)
            using (var focus = Theme.Round(RectangleF.Inflate(track, 2.5f, 2.5f), h / 2 + 2.5f))
            using (var pen = new Pen(Theme.Ink, 1.5f)) g.DrawPath(pen, focus);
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

    // Repaint the closed box: theme border and a chevron instead of the classic white arrow button.
    protected override void WndProc(ref Message m)
    {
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
        TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, r, Theme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        if ((e.State & DrawItemState.Focus) != 0 && (e.State & DrawItemState.ComboBoxEdit) != 0)
            ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, Theme.Ink, Theme.Back);
    }
}

// A small laptop drawing: lit screen when on, dark screen with a moon when off.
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
        using (var path = Theme.Round(new RectangleF(0, h * 0.84f, w, h * 0.12f), 2))
        using (var b = new SolidBrush(Theme.Ink)) g.FillPath(b, path);

        if (off)
        {
            float d = screen.Height * 0.55f, cx = screen.X + screen.Width / 2 - d / 2, cy = screen.Y + screen.Height / 2 - d / 2;
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, cx, cy, d, d);
            using (var b = new SolidBrush(Theme.Night)) g.FillEllipse(b, cx + d * 0.32f, cy - d * 0.12f, d * 0.9f, d * 0.9f);
        }
    }
}

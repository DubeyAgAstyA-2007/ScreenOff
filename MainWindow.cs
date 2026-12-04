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

    const string CustomItem = "Custom...";
    const string CrashInfo =
        "On: if ScreenOff crashes or is force-closed, the virtual display stays and the laptop screen stays dark. "
        + "Open ScreenOff again and press your shortcut, or restart the PC, to get the screen back.\n\n"
        + "Off: the driver drops the virtual display a few seconds after ScreenOff stops, and the laptop screen "
        + "turns on showing whatever is open. Changing this asks for administrator rights.";
    Action<bool> showCrashInfo;

    const string ShortcutHelp ="Press once: screen off. Press twice quickly: screen on.";
    readonly Label shortcutHelp = new Label();
    Native.LowLevelKeyboardProc hookProc; // kept in a field so the GC can't free it while Windows calls it
    IntPtr hook;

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
        using (var g = CreateGraphics()) scale = g.DpiX / 96f;
        ClientSize = new Size(S(632), S(668));

        // Side menu
        var homeNav = new NavItem { Text = "Home", Checked = true };
        var settingsNav = new NavItem { Text = "Settings" };
        var burger = new Burger { Text = "Menu", AccessibleName = "Menu" }; // text is for screen readers; the button draws 3 lines
        Put(this, burger, 12, 12, 40, 36);
        Put(this, homeNav, 12, 58, 128, 38);
        Put(this, settingsNav, 12, 100, 128, 38);
        // Folded: the menu hides and the window narrows to the page; the burger brings it back.
        burger.Click += delegate
        {
            bool open = !homeNav.Visible;
            homeNav.Visible = settingsNav.Visible = open;
            home.Left = settings.Left = S(open ? 152 : 56);
            ClientSize = new Size(S(open ? 632 : 536), ClientSize.Height);
        };
        Put(this, home, 152, 0, 480, 668);
        Put(this, settings, 152, 0, 480, 668);
        settings.Visible = false;
        homeNav.CheckedChanged += delegate { if (homeNav.Checked) ShowPage(false); };
        settingsNav.CheckedChanged += delegate { if (settingsNav.Checked) ShowPage(true); };

        // ---- Home ----
        var hero = AddCard(home, 20, 164);
        Put(hero, art, 20, 30, 68, 54);
        status.Font = new Font("Segoe UI Semibold", 15f);
        status.BackColor = hint.BackColor = Theme.Panel;
        Put(hero, status, 104, 24, 170, 34);
        hint.ForeColor = Theme.Muted;
        hint.Font = new Font("Segoe UI", 9.5f);
        Put(hero, hint, 20, 108, 392, 44);
        toggle.Halo = true;
        toggle.Click += delegate { app.ToggleFromWindow(); };
        Put(hero, toggle, 266, 26, 160, 68);

        Section(home, "Remote play display", 204);
        var display = AddCard(home, 232, 136, 68);
        modeNote.Text = "Used while the laptop screen is off";
        Row(display, 0, "Resolution", modeNote, resolution);
        Row(display, 68, "Refresh rate", null, rate);
        resolution.AccessibleName = "Resolution";
        rate.AccessibleName = "Refresh rate";
        FillModes();
        resolution.SelectedIndexChanged += delegate { ModeChanged(resolution); };
        rate.SelectedIndexChanged += delegate { ModeChanged(rate); };

        // First-run setup: only shown while the driver is missing.
        setup = AddCard(home, 392, 136);
        setupTitle = Text_(setup, "Set up the virtual display driver", 18, 16, 396, 24, Theme.Ink, 10f);
        Text_(setup, "Without it the screen is only covered in black. Installs SudoVDA " + Driver.PinnedVersion + ".", 18, 42, 396, 38, Theme.Muted, 9f);
        Put(setup, setupDownload, 14, 84, 190, 40);
        Put(setup, setupBrowse, 208, 84, 120, 40);

        footer.ForeColor = Theme.Muted;
        footer.Font = new Font("Segoe UI", 9f);
        Put(home, footer, 24, 636, 432, 22);

        // ---- Settings ----
        Section(settings, "Shortcut", 16);
        var keys = AddCard(settings, 44, 96);
        Row(keys, 0, "Turn screen off / on", shortcutNote, null);
        shortcutNote.ForeColor = Theme.Ink; // set again after Row, which greys descriptions
        shortcutHelp.Text = ShortcutHelp;
        shortcutHelp.BackColor = Theme.Panel; shortcutHelp.ForeColor = Theme.Muted; shortcutHelp.Font = new Font("Segoe UI", 9f);
        Put(keys, shortcutHelp, 18, 62, 400, 20);
        Put(keys, change, 238, 14, 106, 40);
        Put(keys, reset, 344, 14, 78, 40);
        change.Text = "Change";
        reset.Text = "Reset";
        change.Click += delegate { CaptureKeys(!capturing); };
        reset.Click += delegate { CaptureKeys(false); Apply(Hotkey.DefaultMods, Hotkey.DefaultKey); };

        Section(settings, "Behavior", 154);
        var behavior = AddCard(settings, 182, 136, 68);
        var startNote = new Label { Text = "Opens in the tray when you sign in" };
        Row(behavior, 0, "Start with Windows", startNote, startup);
        Row(behavior, 68, "Crash protection", crashNote, crash);
        startup.AccessibleName = "Start with Windows";
        crash.AccessibleName = "Crash protection";
        startup.CheckedChanged += delegate { if (!loading) AutoStart.Set(startup.Checked); RefreshStatus(); };
        crash.CheckedChanged += delegate { if (!loading) CrashChanged(); };

        // "Details" folds out a short explanation; everything below moves down and the window grows.
        var details = new LinkLabel { Text = "Details ▾", AutoSize = false, BackColor = Theme.Panel, Font = new Font("Segoe UI", 9f),
            LinkColor = Theme.Lit, ActiveLinkColor = Theme.Ink, LinkBehavior = LinkBehavior.HoverUnderline };
        Put(behavior, details, 136, 83, 90, 20);
        details.BringToFront(); // above the row title's label
        var crashInfo = Text_(behavior, CrashInfo, 18, 132, 396, 124, Theme.Muted, 9f);
        crashInfo.Visible = false;
        showCrashInfo = open =>
        {
            if (open == crashInfo.Visible) return;
            int d = S(open ? 128 : -128), below = behavior.Bottom;
            foreach (Control c in settings.Controls) if (c.Top >= below) c.Top += d;
            behavior.Height += d;
            crashInfo.Visible = open;
            details.Text = open ? "Details ▴" : "Details ▾";
            settings.Height += d;
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + d);
        };
        details.LinkClicked += delegate { showCrashInfo(!crashInfo.Visible); };

        Section(settings, "Appearance", 332);
        var look = AddCard(settings, 360, 68);
        Row(look, 0, "Accent color", null, null);
        for (int i = 0; i < Accents.Length; i++)
        {
            var sw = new Swatch(Color.FromArgb(255, Color.FromArgb(Accents[i])), AccentNames[i]);
            sw.Checked = Accents[i] == Settings.Accent;
            int value = Accents[i];
            sw.CheckedChanged += delegate { if (sw.Checked) { Settings.Accent = value; Settings.Save(); Invalidate(true); } };
            Put(look, sw, 236 + i * 36, 20, 28, 28);
        }

        Section(settings, "Virtual display driver", 442);
        var card = AddCard(settings, 470, 184);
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
        if (!showSettings) showCrashInfo(false); // Home keeps the normal window height
        settings.Visible = showSettings;
        home.Visible = !showSettings;
        RefreshStatus();
    }

    // ---------- shortcut ----------
    // While capturing, a low-level keyboard hook sees keys before Windows, Explorer or any other program,
    // so a combination that is already taken is caught and blocked instead of launching its program.
    void CaptureKeys(bool on)
    {
        if (on == capturing) return;
        capturing = on;
        app.PauseHotkey(on);
        if (on)
        {
            if (hookProc == null) hookProc = KeyboardHook;
            hook = Native.SetWindowsHookExW(13 /*WH_KEYBOARD_LL*/, hookProc, Native.GetModuleHandleW(null), 0);
        }
        else if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        ShowShortcut(on ? "Press the new keys now..." : null, false);
        shortcutHelp.Text = on ? "Esc cancels. Use Ctrl or Alt with a key, or F1-F24." : ShortcutHelp;
        change.Text = on ? "Cancel" : "Change";
    }

    void ShowShortcut(string text, bool warn)
    {
        shortcutNote.Text = text ?? "Current: " + App.HotkeyText;
        shortcutNote.ForeColor = warn ? Theme.Warn : Theme.Ink;
    }

    IntPtr KeyboardHook(int code, IntPtr wParam, IntPtr lParam)
    {
        int msg = wParam.ToInt32();
        if (code < 0 || !capturing || (msg != 0x100 && msg != 0x104)) // only key presses (WM_KEYDOWN, WM_SYSKEYDOWN)
            return Native.CallNextHookEx(hook, code, wParam, lParam);
        var key = (Keys)Marshal.ReadInt32(lParam);
        if (key == Keys.LControlKey || key == Keys.RControlKey || key == Keys.LMenu || key == Keys.RMenu ||
            key == Keys.LShiftKey || key == Keys.RShiftKey || key == Keys.LWin || key == Keys.RWin)
            return Native.CallNextHookEx(hook, code, wParam, lParam); // wait for the main key
        int mods = (Down(Keys.Menu) ? 1 : 0) | (Down(Keys.ControlKey) ? 2 : 0) | (Down(Keys.ShiftKey) ? 4 : 0);
        BeginInvoke(new Action(delegate { Captured(mods, key); })); // the hook must return fast
        return new IntPtr(1); // swallowed: the key's old owner never sees it
    }

    static bool Down(Keys k) { return (Native.GetAsyncKeyState((int)k) & 0x8000) != 0; }

    void Captured(int mods, Keys key)
    {
        if (!capturing) return;
        if (key == Keys.Escape && mods == 0) { CaptureKeys(false); return; }
        if (!Hotkey.Valid(mods, (int)key)) { ShowShortcut(Hotkey.Text(mods, (int)key) + " can't be used. Try again.", true); return; }
        CaptureKeys(false);
        Apply(mods, (int)key);
    }

    void Apply(int mods, int key)
    {
        var error = app.SetHotkey(mods, key);
        SetState(isOff);
        ShowShortcut(error == null ? null : "Not changed: " + Hotkey.Text(mods, key) + " is in use.", error != null);
        if (error != null)
            MessageBox.Show(this, error + "\n\nYour shortcut is still " + App.HotkeyText + ".", "Shortcut already in use",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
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

    // Presets, then the saved custom value (if any), then "Custom...".
    void FillModes()
    {
        loading = true;
        resolution.Items.Clear();
        resolution.Items.AddRange(ResolutionNames);
        int r = IndexOfResolution(Settings.Width, Settings.Height);
        if (r < 0) r = resolution.Items.Add(Settings.Width + " × " + Settings.Height + " (custom)");
        resolution.Items.Add(CustomItem);
        resolution.SelectedIndex = r;
        rate.Items.Clear();
        rate.Items.AddRange(RateNames);
        int h = Array.IndexOf(Rates, Settings.Hz);
        if (h < 0) h = rate.Items.Add(Settings.Hz + " Hz (custom)");
        rate.Items.Add(CustomItem);
        rate.SelectedIndex = h;
        loading = false;
    }

    void ModeChanged(DarkCombo combo)
    {
        if (loading) return;
        if ((string)combo.SelectedItem == CustomItem)
        {
            BeginInvoke(new Action(delegate { AskCustom(combo == resolution); })); // after the list closes
            return;
        }
        if (resolution.SelectedIndex < Resolutions.GetLength(0))
        {
            Settings.Width = Resolutions[resolution.SelectedIndex, 0];
            Settings.Height = Resolutions[resolution.SelectedIndex, 1];
        }
        if (rate.SelectedIndex < Rates.Length) Settings.Hz = Rates[rate.SelectedIndex];
        SaveMode();
    }

    void AskCustom(bool size)
    {
        int[] v = size
            ? NumberDialog.Ask(this, scale, "Custom resolution", "Use your phone's screen size for the sharpest picture.",
                new[] { "Width", "Height" }, new[] { Settings.Width > 0 ? Settings.Width : 1920, Settings.Width > 0 ? Settings.Height : 1080 },
                new[] { 640, 360 }, new[] { 7680, 4320 })
            : NumberDialog.Ask(this, scale, "Custom refresh rate", "Match your phone's screen for the smoothest picture.",
                new[] { "Hz" }, new[] { Settings.Hz > 0 ? Settings.Hz : 60 }, new[] { 24 }, new[] { 500 });
        if (v != null)
        {
            if (size) { Settings.Width = v[0]; Settings.Height = v[1]; }
            else Settings.Hz = v[0];
        }
        FillModes(); // shows the new value, or the old choice after Cancel
        if (v != null) SaveMode();
    }

    void SaveMode()
    {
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
        string hk = App.HotkeyText;
        int cut = hk.LastIndexOf('+');
        hint.Text = hk + " to turn the display off.\n"
            + (cut >= 0 ? "Hold " + hk.Substring(0, cut) + ", double-tap " + hk.Substring(cut + 1) + " to turn it on."
                        : "Double-tap " + hk + " to turn it on.");
        if (!capturing) ShowShortcut(null, false);
        toggle.Text = off ? "Turn on" : "Turn off";
        toggle.AccessibleName = off ? "Turn laptop screen on" : "Turn laptop screen off";
        toggle.Lit = off;
        toggle.Invalidate();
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
        // Only hide: the tray and the shortcut keep using this window. Shutdown is the one real close.
        if (e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.ApplicationExitCall) { e.Cancel = true; Hide(); Native.Trim(); }
        base.OnFormClosing(e);
    }

    [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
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
                        var gr = RectangleF.Inflate(r, m * i / 6f, m * i / 6f);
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
            Color ink = !Enabled ? Theme.Muted : Lit ? Theme.Night : Theme.Ink;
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
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? Theme.Muted : Secondary ? Theme.Ink : Theme.Night,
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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Back);
        if (hover || (Focused && ShowFocusCues))
            using (var path = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Height * 0.15f))
            using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, path);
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
        int dark = 1, caption = ColorTranslator.ToWin32(Theme.Back);
        MainWindow.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
        MainWindow.DwmSetWindowAttribute(Handle, 35, ref caption, 4);
    }
}

// The ScreenOff window, laid out like Windows 11 Settings: side menu with Home and Settings pages.
// Closing it only hides it; ScreenOff keeps running in the tray.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Theme
{
    // Controls read these when they are built, so a theme change rebuilds the window (App.Rebuild).
    public static Color Back, Panel, Line, Ink, Muted, Lit, Warn, OnAccent;
    public static readonly Color Bad = Color.FromArgb(232, 72, 72); // problem dot, readable on both themes
    public static readonly Color Good = Color.FromArgb(120, 220, 160),
        Night = Color.FromArgb(10, 11, 16); // the "screen off" picture: dark in every theme
    public static bool Dark { get; private set; }
    static int current = -1;

    // Picks the colours from Settings.ThemeMode (0 System, 1 Night, 2 Day) and Settings.Oled. True when they changed.
    public static bool Apply()
    {
        bool dark = Settings.ThemeMode == 1 || Settings.ThemeMode == 0 && SystemDark();
        bool black = dark && Settings.Oled;
        int next = (dark ? 1 : 0) | (black ? 2 : 0);
        if (next == current) return false;
        current = next;
        Dark = dark;
        if (dark)
        {
            Back = black ? Color.Black : Color.FromArgb(24, 25, 30);
            Panel = black ? Color.Black : Color.FromArgb(34, 36, 43);
            Line = black ? Color.FromArgb(62, 64, 74) : Color.FromArgb(50, 53, 63); // black cards keep a visible outline
            Ink = Color.FromArgb(243, 243, 245); Muted = Color.FromArgb(168, 172, 184);
            Lit = Color.FromArgb(120, 170, 255); Warn = Color.FromArgb(255, 170, 110); OnAccent = Night;
        }
        else
        {
            Back = Color.FromArgb(243, 243, 246); Panel = Color.White; Line = Color.FromArgb(218, 220, 226);
            Ink = Color.FromArgb(26, 27, 32); Muted = Color.FromArgb(92, 96, 108);
            Lit = Color.FromArgb(0, 95, 184); Warn = Color.FromArgb(176, 80, 0); OnAccent = Night; // dark text keeps the accents bright in Day too
        }
        return true;
    }

    static bool SystemDark()
    {
        var v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
        return v is int && (int)v == 0;
    }

    // The accents are pale; Day mode deepens them slightly so they show on the light page.
    public static Color Shade(int rgb)
    {
        var c = Color.FromArgb(255, Color.FromArgb(rgb));
        return Dark ? c : Mix(c, Color.Black, 0.2f); // a touch deeper on the light page; dark text stays above 5:1
    }

    public static Color Accent { get { return Shade(Settings.Accent); } }
    public static Color AccentHover { get { return Mix(Accent, Color.White, 0.25f); } } // text on accents is dark, so lighter hover stays readable
    // Hover/selected fill on the page background; OLED makes Panel == Back, so tint toward Ink there.
    public static Color Raised { get { return Panel == Back ? Mix(Back, Ink, 0.12f) : Panel; } }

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

    readonly Label status = new Label(), hint = new Label(), modeNote = new Label(), crashNote = new Label();
    // Driver status bars: top of Settings always, Home only when something is wrong.
    Label dotS, textS, dotH, textH;
    LinkLabel fixS, fixH;
    Card homeBar, driverCard;
    readonly Timer driverTimer = new Timer { Interval = 3000 };
    // 2+ screens: a map on Home picks which ones turn off. Hidden with one screen.
    readonly ScreenMap map = new ScreenMap();
    readonly TextBox renameBox = new TextBox();
    Card screensCard;
    Label screensTitle, screensNote;
    PillButton renameButton;
    bool screensShown;
    EventHandler displayChanged;
    const string ScreensHelp = "Click a screen: dark ones turn off, the others stay on.";
    readonly ToggleSwitch closeKeeps = new ToggleSwitch(), warn = new ToggleSwitch();
    readonly Label shortcutNote = new Label(), driverState = new Label();
    readonly PillButton toggle = new PillButton();
    readonly PillButton setupDownload = Button("Download and install", false), setupBrowse = Button("Browse...", true);
    readonly PillButton download = Button("Install", false), browse = Button("Browse...", true), delete = Button("Uninstall", true), resetDriver = Button("Reset", true);
    readonly PillButton change = Button("", true), reset = Button("Default", true);
    readonly StateArt art = new StateArt();
    readonly DarkCombo resolution = new DarkCombo(), rate = new DarkCombo();
    readonly ToggleSwitch startup = new ToggleSwitch(), crash = new ToggleSwitch();
    readonly Panel home = new Panel(), settings = new Panel(), auto = new Panel();
    readonly ToggleSwitch streamOff = new ToggleSwitch(), streamOn = new ToggleSwitch(), appOff = new ToggleSwitch();
    readonly Label padNote = new Label(), appNote = new Label();
    readonly PillButton padChange = Button("Change", true), padReset = Button("Reset", true), chooseApp = Button("Add...", true);
    AppList appList; // the apps and games under "Turn off screen when an app or game opens"
    Card setup;
    Label setupTitle;

    const string CustomItem = "Custom...";
    const string CrashInfo =
        "On: if ScreenOff crashes or is force-closed, the virtual display stays and the laptop screen stays dark. "
        + "Open ScreenOff again and press your shortcut, or restart the PC, to get the screen back. "
        + "Or press Windows+P, then Up arrow 3 times and Enter (PC screen only), and turn the brightness up: "
        + "the menu opens on the dark screen, so you press these blind.\n\n"
        + "Off: the driver drops the virtual display a few seconds after ScreenOff stops, and the laptop screen "
        + "turns on showing whatever is open. Changing this asks for administrator rights.";
    const string StreamInfo =
        "ScreenOff watches Steam's activity log to see when Remote Play starts and stops.\n\n"
        + "Starts: the laptop screen turns off once the stream is running.\n"
        + "Stops: the screen turns back on. A Wi-Fi drop, a phone call or closing Steam Link also count as a stop, "
        + "so the screen can light up while you are away.\n\n"
        + "Experimental: a Steam update could change its log and stop this from working.";
    const string PadInfo =
        "Works with any controller Windows sees: Xbox, PlayStation, Switch and others, with their extra and back buttons. "
        + "While a game streams, Steam hands the PC an Xbox-style pad, so back paddles count only when Steam Input maps them to a button.\n\n"
        + "Use 2 to 4 buttons. If a game already uses your combo, add a third or fourth button. Pressing them all twice is hard to time: hold all but one and tap the last one twice instead.\n\n"
        + "At the desktop Steam may turn the controller into a mouse, and the combo does nothing. Then open "
        + "Steam > Settings > Controller > Desktop Layout and add a chord that presses your keyboard shortcut.";
    const string ScaleNote = "Experimental. Streamed text size";
    static readonly string SteamInfo =
        "1. Click Add. Steam opens its \"Add a Non-Steam Game\" window.\n"
        + "2. Click Browse... at the bottom of that window.\n"
        + "3. Click the file name box, press Ctrl+V (ScreenOff copied the path for you), then click Open.\n"
        + "4. Check the program is ticked and click Add Selected Programs.\n"
        + "It now shows in your Steam library and in Big Picture, so you can start it from Remote Play. "
        + "Its pictures appear after Steam restarts. Screen toggle turns the laptop screen off, or back on if it is off, without opening a window.\n"
        + "Copy path copies the location again, for when Steam's window is already open.\n"
        + "Moved ScreenOff to another folder? Steam still points to the old place, so the tile stops working. "
        + "Add it again here, then remove the old tile in Steam (right-click it > Manage > Remove non-Steam game from your library).";
    const string ResetInfo =
        "Reset fixes a virtual display driver that stopped working (red dot at the top of Settings). With one administrator prompt it:\n"
        + "1. Downloads a fresh copy of the recommended version ({0}) and checks the file.\n"
        + "2. Removes the current driver.\n"
        + "3. Installs the fresh copy.\n"
        + "Your current driver is only removed once the fresh copy is ready. If the download fails (no internet), "
        + "ScreenOff asks you to pick a driver file you already have. Windows may ask you to restart afterwards.";
    const string ScaleInfo =
        "Sets how big text and icons look on the streamed screen, like Windows Settings > Display > Scale, "
        + "but only for the virtual display. Your laptop screen keeps its own scale. It applies while the laptop screen is off.\n\n"
        + "Experimental: Windows has no official way for apps to change this, so ScreenOff uses the same hidden switch "
        + "Windows Settings uses. A Windows update could stop it working; the note under Scale then says so and nothing else changes. "
        + "Very large sizes are refused when the resolution is too small for them.";
    static readonly int[] Scales = { 100, 125, 150, 175, 200, 225, 250, 300 };
    readonly Label scaleNote = new Label();
    readonly Label steamNote = new Label(), toggleNote = new Label();
    Card steamCard; // "Add to Steam library", where the first-run guide leads
    readonly DarkCombo scaleBox = new DarkCombo();
    readonly NavItem homeNav = new NavItem { Text = "Home" }, settingsNav = new NavItem { Text = "Settings" }, autoNav = new NavItem { Text = "Automation" };
    bool backHome; // a recording started from Home's Edit button: return to Home when it ends
    readonly List<Action> foldAll = new List<Action>(); // closes every Details panel when the page changes

    const string ShortcutHelp ="Press once: screen off. Press twice quickly: screen on.";
    readonly Label shortcutHelp = new Label();
    Native.LowLevelKeyboardProc hookProc; // kept in a field so the GC can't free it while Windows calls it
    IntPtr hook;

    int S(float v) { return (int)Math.Round(v * scale); }
    void Put(Control parent, Control c, float x, float y, float w, float h)
    {
        c.SetBounds(S(x), S(y), S(w), S(h));
        // Cards widen with the window: the right-hand column (x >= 230) follows the right edge, text spanning both stretches.
        if (parent is Card && x >= 230) c.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        else if (parent is Card && c is Label && x + w > 230) c.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        parent.Controls.Add(c);
    }

    static PillButton Button(string text, bool secondary)
    {
        return new PillButton { Text = text, AccessibleName = text, Secondary = secondary, Font = new Font("Segoe UI Semibold", 9.5f) };
    }

    // 0 Home, 1 Settings, 2 Automation: a rebuilt window reopens on the same page.
    public int PageIndex { get { return settings.Visible ? 1 : auto.Visible ? 2 : 0; } }

    public MainWindow(App app, int page = 0)
    {
        this.app = app;
        SuspendLayout();
        Text = "ScreenOff";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10f);
        BackColor = Theme.Back;
        ForeColor = Theme.Ink;
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None; // scaled by hand: fonts are in points, sizes go through S()
        using (var g = CreateGraphics()) scale = g.DpiX / 96f;
        ClientSize = new Size(S(632), Math.Min(S(708), Screen.PrimaryScreen.WorkingArea.Height - S(48)));

        // Side menu
        homeNav.Checked = true;
        var burger = new Burger { Text = "Menu", AccessibleName = "Menu" }; // text is for screen readers; the button draws 3 lines
        Put(this, burger, 12, 12, 40, 36);
        Put(this, homeNav, 12, 58, 128, 38);
        Put(this, autoNav, 12, 100, 128, 38);
        Put(this, settingsNav, 12, 142, 128, 38);
        // Folded: the menu hides and the window narrows to the page; the burger brings it back.
        burger.Click += delegate
        {
            bool open = !homeNav.Visible;
            homeNav.Visible = settingsNav.Visible = autoNav.Visible = open;
            FitMenu(open);
        };
        foreach (var p in new[] { home, settings, auto })
        {
            Put(this, p, 152, 0, 480, 668);
            p.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            // Pages taller than the window scroll down; never sideways (cards already follow the width).
            p.HorizontalScroll.Maximum = 0;
            p.HorizontalScroll.Visible = false;
            p.AutoScroll = true;
            p.AutoScrollMargin = new Size(0, S(24)); // room below the last card, so its bottom border isn't cut off
            p.HandleCreated += (o, e) => SetWindowTheme(((Control)o).Handle, Theme.Dark ? "DarkMode_Explorer" : "Explorer", null); // scrollbar in the theme
        }
        settings.Visible = auto.Visible = false;
        homeNav.CheckedChanged += delegate { if (homeNav.Checked) ShowPage(home); };
        settingsNav.CheckedChanged += delegate { if (settingsNav.Checked) ShowPage(settings); };
        autoNav.CheckedChanged += delegate { if (autoNav.Checked) ShowPage(auto); };

        // ---- Home ----
        var hero = AddCard(home, 20, 228);
        Put(hero, art, 20, 30, 68, 54);
        status.Font = new Font("Segoe UI Semibold", 15f);
        status.BackColor = hint.BackColor = Theme.Panel;
        Put(hero, status, 104, 24, 158, 34); // must end before the toggle at 266, or it paints over the glow
        hint.ForeColor = Theme.Muted;
        hint.Font = new Font("Segoe UI", 9.5f);
        Put(hero, hint, 20, 108, 308, 108); // ends before the Edit buttons at 336
        hint.AutoEllipsis = true; // a long controller combo ends in "..." instead of a half-cut line
        toggle.Halo = true;
        toggle.Click += delegate { app.ToggleFromWindow(); };
        Put(hero, toggle, 266, 26, 160, 68);
        var editKeys = Button("Edit", true);
        var editPad = Button("Edit", true);
        editKeys.AccessibleName = "Edit keyboard shortcut";
        editPad.AccessibleName = "Edit controller combo";
        Put(hero, editKeys, 336, 116, 86, 36);
        Put(hero, editPad, 336, 172, 86, 36);
        editKeys.BringToFront(); editPad.BringToFront(); // above the hint label
        editKeys.Click += delegate { EditFromHome(true); };
        editPad.Click += delegate { EditFromHome(false); };

        // Built hidden in the Streamed screen's place; ShowScreens moves the rest down when there are 2+ screens.
        screensTitle = Section(home, "Screens", 268);
        screensCard = AddCard(home, 296, 216);
        map.AccessibleName = "Screens. Arrow keys pick a screen, Space switches it between turns off and stays on.";
        Put(screensCard, map, 14, 14, 404, 146);
        map.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        screensNote = Text_(screensCard, ScreensHelp, 18, 170, 310, 36, Theme.Muted, 9f);
        renameBox.BackColor = Theme.Panel; renameBox.ForeColor = Theme.Ink; renameBox.BorderStyle = BorderStyle.FixedSingle;
        renameBox.Font = new Font("Segoe UI", 10f); renameBox.MaxLength = 40; renameBox.Visible = false;
        renameBox.AccessibleName = "Screen name";
        Put(screensCard, renameBox, 18, 174, 300, 28);
        renameButton = Button("Rename", true);
        renameButton.AccessibleName = "Rename the selected screen";
        Put(screensCard, renameButton, 336, 170, 86, 36);
        renameButton.Click += delegate { if (renameBox.Visible) Rename(true); else StartRename(); };
        renameBox.KeyDown += (s, e) =>
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape) { Rename(e.KeyCode == Keys.Enter); e.SuppressKeyPress = true; }
        };
        map.Toggled += ToggleScreen;
        map.SelectedChanged += delegate { if (renameBox.Visible) Rename(true); };
        screensTitle.Visible = screensCard.Visible = false;

        Section(home, "Streamed screen (while the laptop screen is off)", 268);
        var display = AddCard(home, 296, 204, 68, 136);
        modeNote.Text = "Match the device you stream to";
        Row(display, 0, "Resolution", modeNote, resolution);
        Row(display, 68, "Refresh rate", null, rate);
        Row(display, 136, "Scale", scaleNote, scaleBox);
        scaleNote.ForeColor = Theme.Warn;
        resolution.AccessibleName = "Resolution";
        rate.AccessibleName = "Refresh rate";
        scaleBox.AccessibleName = "Scale";
        FillModes();
        resolution.SelectedIndexChanged += delegate { ModeChanged(resolution); };
        rate.SelectedIndexChanged += delegate { ModeChanged(rate); };
        scaleBox.Items.Add("Windows default");
        foreach (int s in Scales) scaleBox.Items.Add(s + "%");
        scaleBox.SelectedIndex = Math.Max(0, Array.IndexOf(Scales, Settings.Scale) + 1);
        scaleBox.SelectedIndexChanged += delegate { Settings.Scale = scaleBox.SelectedIndex == 0 ? 0 : Scales[scaleBox.SelectedIndex - 1]; SaveScale(); };
        scaleNote.Text = ScaleNote;
        Details(home, display, 70, 136, ScaleInfo);

        // First-run setup: only shown while the driver is missing.
        setup = AddCard(home, 524, 136);
        setupTitle = Text_(setup, "Set up the virtual display driver", 18, 16, 396, 24, Theme.Ink, 10f);
        Text_(setup, "Without it ScreenOff can only cover the screen in black; the backlight stays on. One click installs it.", 18, 42, 396, 38, Theme.Muted, 9f);
        Put(setup, setupDownload, 14, 84, 190, 40);
        Put(setup, setupBrowse, 208, 84, 120, 40);

        homeBar = Bar(home, 524, out dotH, out textH, out fixH); // same spot as setup: only one shows at a time
        ShowScreens();
        displayChanged = delegate { if (IsHandleCreated) BeginInvoke(new Action(ShowScreens)); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += displayChanged;

        // ---- Settings ----
        Bar(settings, 16, out dotS, out textS, out fixS);
        Section(settings, "Keyboard", 88);
        var keys = AddCard(settings, 116, 96);
        Row(keys, 0, "Keyboard shortcut", shortcutNote, null);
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

        Section(settings, "Controller", 226);
        var pad = AddCard(settings, 254, 96);
        Row(pad, 0, "Controller shortcut", padNote, null);
        padNote.ForeColor = Theme.Ink;
        Text_(pad, "Hold the others, tap the last one: once = off, twice quickly = on.", 18, 62, 400, 20, Theme.Muted, 9f);
        Put(pad, padChange, 238, 14, 106, 40);
        Put(pad, padReset, 344, 14, 78, 40);
        padChange.Click += delegate { CapturePad(true); };
        padReset.Click += delegate { Settings.PadCombo = Pad.DefaultCombo; Settings.Save(); CapturePad(false); };
        Details(settings, pad, 150, 0, PadInfo);

        Section(settings, "Behavior", 364);
        var behavior = AddCard(settings, 392, 272, 68, 136, 204);
        var startNote = new Label { Text = "Starts hidden in the tray (by the clock)" };
        Row(behavior, 0, "Start with Windows", startNote, startup);
        Row(behavior, 68, "Keep screen off if it crashes", crashNote, crash);
        Row(behavior, 136, "Keep running in the tray when closed", new Label { Text = "Off: closing asks whether to minimize or exit" }, closeKeeps);
        closeKeeps.AccessibleName = "Close button keeps ScreenOff running";
        closeKeeps.Checked = Settings.CloseKeeps;
        closeKeeps.CheckedChanged += delegate { Settings.CloseKeeps = closeKeeps.Checked; Settings.Save(); };
        Row(behavior, 204, "Warn 10 s before turning off", new Label { Text = "When you press the shortcut or a listed app starts" }, warn);
        warn.AccessibleName = "Warn 10 seconds before the shortcut or an app turns the screen off";
        warn.Checked = Settings.Warn;
        warn.CheckedChanged += delegate { Settings.Warn = warn.Checked; Settings.Save(); };
        startup.AccessibleName = "Start with Windows";
        crash.AccessibleName = "Keep the laptop screen off if ScreenOff crashes";
        startup.CheckedChanged += delegate { if (!loading) AutoStart.Set(startup.Checked); RefreshStatus(); };
        crash.CheckedChanged += delegate { if (!loading) CrashChanged(); };

        Details(settings, behavior, 136, 68, CrashInfo);

        Section(settings, "Appearance", 678);
        var look = AddCard(settings, 706, 192, 124);
        var themeMode = new DarkCombo { AccessibleName = "Theme" };
        Row(look, 0, "Theme", null, themeMode);
        themeMode.Items.AddRange(new object[] { "System", "Night", "Day" });
        themeMode.SelectedIndex = Settings.ThemeMode;
        themeMode.SelectedIndexChanged += delegate { Settings.ThemeMode = themeMode.SelectedIndex; Settings.Save(); Restyle(); };
        var oled = new TickBox { Text = "Pure black background (OLED)", Checked = Settings.Oled, Enabled = Theme.Dark };
        Put(look, oled, 18, 62, 300, 26);
        Text_(look, "Dark theme only. Saves power on OLED screens.", 46, 88, 368, 20, Theme.Muted, 9f);
        oled.CheckedChanged += delegate { Settings.Oled = oled.Checked; Settings.Save(); Restyle(); };
        Row(look, 124, "Accent color", null, null);
        for (int i = 0; i < Accents.Length; i++)
        {
            var sw = new Swatch(Theme.Shade(Accents[i]), AccentNames[i]);
            sw.Checked = Accents[i] == Settings.Accent;
            int value = Accents[i];
            sw.CheckedChanged += delegate { if (sw.Checked) { Settings.Accent = value; Settings.Save(); Invalidate(true); } };
            Put(look, sw, 236 + i * 36, 144, 28, 28);
        }

        Section(settings, "Virtual display driver", 912);
        var card = driverCard = AddCard(settings, 940, 188);
        driverState.BackColor = Theme.Panel;
        Put(card, driverState, 18, 14, 396, 24);
        Put(card, download, 14, 44, 112, 40);
        Put(card, browse, 132, 44, 100, 40);
        Put(card, delete, 238, 44, 96, 40);
        Put(card, resetDriver, 340, 44, 82, 40);
        resetDriver.AccessibleName = "Reset the virtual display driver";
        Text_(card, "Install gets the recommended version (" + Driver.PinnedVersion + "). Browse installs a driver .zip you have, "
            + "for example a newer SudoVDA build. Uninstall removes it; Reset reinstalls it when it breaks.", 18, 92, 396, 56, Theme.Muted, 9f);
        Details(settings, card, 18, 141, string.Format(ResetInfo, Driver.PinnedVersion), "What Reset does");

        var steamTitle = Section(settings, "Add to Steam library", 1142);
        float steamTitleW = TextRenderer.MeasureText(steamTitle.Text, steamTitle.Font).Width / scale + 4;
        steamTitle.Width = S(steamTitleW);
        Put(settings, new Label { Text = "Easier to reach in Big Picture mode", Font = new Font("Segoe UI", 9f), ForeColor = Theme.Muted },
            26 + steamTitleW + 6, 1144, 422 - steamTitleW, 22);
        var steam = AddCard(settings, 1170, 168, 68);
        Row(steam, 0, "ScreenOff", steamNote, null);
        Row(steam, 68, "Screen off/on tile", toggleNote, null);
        var copySteam = Button("Copy path", true);
        var addSteam = Button("Add", true);
        var copyToggle = Button("Copy path", true);
        var addToggle = Button("Add", true);
        copySteam.AccessibleName = "Copy ScreenOff's path";
        addSteam.AccessibleName = "Add ScreenOff to Steam";
        copyToggle.AccessibleName = "Copy the screen toggle's path";
        addToggle.AccessibleName = "Add the screen toggle to Steam";
        Put(steam, copySteam, 238, 14, 106, 40);
        Put(steam, addSteam, 344, 14, 78, 40);
        Put(steam, copyToggle, 238, 82, 106, 40);
        Put(steam, addToggle, 344, 82, 78, 40);
        // Paths are read when clicked, from wherever ScreenOff runs now: never a fixed install folder.
        copySteam.Click += delegate { CopyPath(Application.ExecutablePath, steamNote); };
        addSteam.Click += delegate { if (CopyPath(Application.ExecutablePath, steamNote)) OpenSteamAdd(steamNote); };
        copyToggle.Click += delegate { if (MakeToggle()) CopyPath(App.ToggleExe, toggleNote); };
        addToggle.Click += delegate { if (MakeToggle() && CopyPath(App.ToggleExe, toggleNote)) OpenSteamAdd(toggleNote); };
        Details(settings, steam, 18, 127, SteamInfo, "How to add to Steam");
        RefreshSteam();
        Activated += delegate { RefreshSteam(); }; // back from Steam's add window
        steamCard = steam;
        // First time the window opens: walk new users to the Steam section, once.
        Shown += delegate { if (!Settings.GuideSeen && InSteam(Application.ExecutablePath) == 0) BeginInvoke((Action)ShowGuide); };

        setupDownload.Click += delegate { InstallDownload(); };
        download.Click += delegate { InstallDownload(); };
        setupBrowse.Click += delegate { InstallBrowse(); };
        browse.Click += delegate { InstallBrowse(); };
        delete.Click += delegate { DeleteDriver(); };
        resetDriver.Click += delegate { ResetDriver(); };
        driverTimer.Tick += delegate { if (Visible && WindowState != FormWindowState.Minimized) RefreshDriver(); };
        driverTimer.Start();

        // ---- Automation ----
        Section(auto, "Turn the laptop screen off or on by itself", 16);
        var apps = AddCard(auto, 44, 76, 68);
        Row(apps, 0, "Turn off screen when an app or game opens", appNote, appOff);
        appNote.Width = S(230);
        Put(apps, chooseApp, 278, 16, 76, 36); // narrow: the long title needs the room
        chooseApp.AccessibleName = "Add apps or games";
        chooseApp.BringToFront(); // above the row title, which is wide on toggle rows
        appOff.AccessibleName = "Turn off screen when an app or game opens";
        appList = new AppList(scale) { Confirm = App.Confirm };
        var items = new List<AppItem>();
        foreach (var entry in Settings.Apps(Settings.TriggerApp))
            items.Add(new AppItem { Path = entry.TrimStart('*'), Enabled = !entry.StartsWith("*") });
        appList.SetItems(items);
        Put(apps, appList, 1, 69, 430, appList.Height / scale);
        appList.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        apps.Height = appList.Bottom + S(8);
        // The list grows and shrinks (adds, deletes, Show all): the card and everything under it follow.
        appList.SizeChanged += delegate
        {
            int d = appList.Bottom + S(8) - apps.Height;
            if (d == 0) return;
            foreach (Control c in auto.Controls) if (c.Top >= apps.Bottom) c.Top += d;
            apps.Height += d;
        };
        appList.Changed += delegate { SaveApps(); };
        appOff.Checked = Settings.AppOff && items.Count > 0;
        ShowAppCount();
        appOff.CheckedChanged += delegate
        {
            if (appOff.Checked && appList.Items.Count == 0 && !AddApps()) { appOff.Checked = false; return; }
            Settings.AppOff = appOff.Checked; Settings.Save();
        };
        chooseApp.Click += delegate { AddApps(); };

        var trig = AddCard(auto, apps.Bottom / scale + 24, 168, 68);
        Row(trig, 0, "Turn off when Remote Play starts", new Label { Text = "Experimental. Steam Remote Play only" }, streamOff);
        Row(trig, 68, "Turn on when Remote Play stops", new Label { Text = "Experimental. Steam Remote Play only" }, streamOn);
        foreach (Control c in trig.Controls) if (c is Label && c.Text.StartsWith("Experimental")) c.ForeColor = Theme.Warn;
        Details(auto, trig, 18, 127, StreamInfo, "How Remote Play is detected");
        streamOff.AccessibleName = "Turn off when Remote Play starts";
        streamOn.AccessibleName = "Turn on when Remote Play stops";
        streamOff.Checked = Settings.StreamOff;
        streamOn.Checked = Settings.StreamOn;
        streamOff.CheckedChanged += delegate { Settings.StreamOff = streamOff.Checked; Settings.Save(); };
        streamOn.CheckedChanged += delegate { Settings.StreamOn = streamOn.Checked; Settings.Save(); };
        CapturePad(false);

        // Only now: cards were laid out on pages of their designed width, and their anchors keep that as the
        // reference. Sizing the window earlier made the reference wider than a page with a scrollbar.
        FitMenu(true);
        ResumeLayout(false);
        SetState(false);
        if (page == 1) settingsNav.Checked = true;
        else if (page == 2) autoNav.Checked = true;
    }

    // New colours only show in a new window; build it after this event finishes.
    void Restyle() { if (Theme.Apply()) BeginInvoke(new Action(app.Rebuild)); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { CaptureKeys(false); driverTimer.Dispose(); Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= displayChanged; } // a replaced window must not leave its hook, timer or event behind
        base.Dispose(disposing);
    }

    // Shows the map when 2+ screens are on. While off, the dark screens leave Windows' list, so the map keeps what it had.
    void ShowScreens()
    {
        if (isOff) { screensNote.Text = "Changes apply the next time the screens turn off."; screensNote.ForeColor = Theme.Muted; return; }
        var all = Monitors.Active(VirtualDisplay.VirtualAdapterName);
        map.Set(all);
        screensNote.Text = ScreensHelp; screensNote.ForeColor = Theme.Muted;
        bool show = all.Count >= 2;
        if (show == screensShown) return;
        if (!show && renameBox.Visible) Rename(false);
        int d = S(show ? 264 : -264), top = screensTitle.Top;
        foreach (Control c in home.Controls) if (c != screensCard && c != screensTitle && c.Top >= top) c.Top += d;
        screensTitle.Visible = screensCard.Visible = screensShown = show;
    }

    void ToggleScreen(MonitorInfo m)
    {
        var all = map.All;
        bool next = !Screens.TurnsOff(m, all);
        if (!next && all.FindAll(x => Screens.TurnsOff(x, all)).Count == 1)
        {
            screensNote.Text = "At least one screen has to turn off.";
            screensNote.ForeColor = Theme.Warn;
            return;
        }
        Settings.MonOff[m.Id] = next;
        Settings.Save();
        map.Invalidate();
        screensNote.Text = isOff ? "Changes apply the next time the screens turn off." : ScreensHelp;
        screensNote.ForeColor = Theme.Muted;
    }

    void StartRename()
    {
        var m = map.Current;
        if (m == null) return;
        renameBox.Text = Screens.Name(m);
        renameBox.Visible = true;
        screensNote.Visible = false;
        renameButton.Text = "Save";
        renameBox.Focus();
        renameBox.SelectAll();
    }

    // keep: false cancels. An empty name or Windows' own name removes the custom one.
    void Rename(bool keep)
    {
        var m = map.Current;
        if (keep && m != null)
        {
            string name = renameBox.Text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (name == "" || name == m.Name) Settings.MonName.Remove(m.Id); else Settings.MonName[m.Id] = name;
            Settings.Save();
            map.Invalidate();
        }
        renameBox.Visible = false;
        screensNote.Visible = true;
        renameButton.Text = "Rename";
        map.Focus();
    }

    // A "Details" link next to a row title that folds out an explanation at the bottom of the card.
    // Everything below the card moves down and the window grows.
    void Details(Panel page, Card card, float linkX, float rowY, string text, string label = "Details")
    {
        var link = new LinkLabel { Text = label + " ▾", AutoSize = false, BackColor = Theme.Panel, Font = new Font("Segoe UI", 9f),
            LinkColor = Theme.Lit, ActiveLinkColor = Theme.Ink, LinkBehavior = LinkBehavior.HoverUnderline };
        link.TextAlign = ContentAlignment.MiddleLeft;
        // Never on top of the row's title: start after its text.
        foreach (Control c in card.Controls)
            if (c is Label && c.Left == S(18) && (c.Top == S(rowY + 13) || c.Top == S(rowY + 22)))
                linkX = Math.Max(linkX, 18 + TextRenderer.MeasureText(c.Text, c.Font).Width / scale + 6);
        // Only as wide as its text, and never over the row's button or switch to its right.
        float linkW = TextRenderer.MeasureText(label + " ▴", link.Font).Width / scale + 4;
        foreach (Control c in card.Controls)
            if (!(c is Label) && c.Left > S(linkX) && c.Top < S(rowY + 60) && c.Bottom > S(rowY))
                linkW = Math.Min(linkW, c.Left / scale - 2 - linkX);
        Put(card, link, linkX, rowY + 11, linkW, 24);
        link.BringToFront(); // above the row title's label
        var info = new Label { Text = text, BackColor = Theme.Panel, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9f), Visible = false };
        info.SetBounds(S(18), card.Height - S(4), card.Width - S(36), S(20));
        info.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        card.Controls.Add(info);
        Action<bool> show = open =>
        {
            if (open == info.Visible) return;
            // Measured when opened, at the card's real width and font size, so no scaling or wording change cuts it off.
            if (open) info.Height = info.GetPreferredSize(new Size(info.Width, 0)).Height + S(12); // the label's own wrapping, not a guess
            int d = (info.Height + S(4)) * (open ? 1 : -1), below = card.Bottom;
            foreach (Control c in page.Controls) if (c.Top >= below) c.Top += d;
            card.Height += d;
            info.Visible = open;
            link.Text = label + (open ? " ▴" : " ▾");
        };
        link.LinkClicked += delegate { show(!info.Visible); };
        foldAll.Add(delegate { show(false); });
    }

    // Pages start right of the menu (or the burger when folded). The minimum width keeps every card at its designed size.
    void FitMenu(bool open)
    {
        // + the scrollbar: a long page shows one, and the cards must not lose its width (right-hand buttons would slide over the left ones).
        int left = S(open ? 152 : 56), min = left + S(480) + SystemInformation.VerticalScrollBarWidth;
        MinimumSize = SizeFromClientSize(new Size(min, S(360)));
        if (ClientSize.Width < min) ClientSize = new Size(min, ClientSize.Height);
        foreach (var p in new[] { home, settings, auto }) p.SetBounds(left, 0, ClientSize.Width - left, ClientSize.Height);
    }

    // Records a new combo in a dialog that shows the controller. At least 2 buttons, so one stray press can't trigger it.
    void CapturePad(bool on)
    {
        if (on)
        {
            long combo = PadDialog.Ask(this, scale, app);
            if (combo != 0) { Settings.PadCombo = combo; Settings.Save(); }
        }
        padNote.Text = "Current: " + Pad.Text(Settings.PadCombo);
        ShowHint(); // Home shows the combo too
    }

    // Picks programs to add (Ctrl+click picks several). True when the list has at least one app afterwards.
    bool AddApps()
    {
        using (var dialog = new OpenFileDialog { Title = "Pick apps or games (Ctrl+click picks several)", Filter = "Programs (*.exe)|*.exe", Multiselect = true })
            if (dialog.ShowDialog(this) == DialogResult.OK)
                foreach (var path in dialog.FileNames) appList.Add(path);
        return appList.Items.Count > 0;
    }

    // Saved as paths separated by '|', '*' in front of a disabled one.
    void SaveApps()
    {
        var parts = new List<string>();
        foreach (var item in appList.Items) parts.Add((item.Enabled ? "" : "*") + item.Path);
        Settings.TriggerApp = string.Join("|", parts.ToArray());
        Settings.Save();
        ShowAppCount();
        if (parts.Count == 0 && appOff.Checked) appOff.Checked = false; // nothing left to watch
    }

    void ShowAppCount()
    {
        int on = appList.Items.FindAll(x => x.Enabled).Count, all = appList.Items.Count;
        appNote.Text = all == 0 ? "Add apps or games with Add..." : all + (all == 1 ? " app, " : " apps, ") + on + " enabled";
    }

    // Home's Edit buttons: open Settings already recording; BackHome returns once it is saved or cancelled.
    void EditFromHome(bool keys)
    {
        if (!keys) { CapturePad(true); return; } // the controller dialog opens over Home
        settingsNav.Checked = true;
        backHome = true;
        CaptureKeys(true);
    }

    bool MakeToggle()
    {
        if (App.UpdateToggleExe(true)) return true;
        toggleNote.Text = "Couldn't create the toggle program";
        toggleNote.ForeColor = Theme.Warn;
        return false;
    }

    bool CopyPath(string exe, Label note)
    {
        try { Clipboard.SetText(exe); }
        catch (ExternalException) { note.Text = "Couldn't copy, try again"; note.ForeColor = Theme.Warn; return false; } // clipboard busy
        note.Text = "Path copied: paste it in Browse";
        note.ForeColor = Theme.Ink;
        return true;
    }

    // Opens Steam's own "Add a Non-Steam Game" window.
    void OpenSteamAdd(Label note)
    {
        try { Process.Start("steam://AddNonSteamGame"); }
        catch (Exception e)
        {
            note.Text = "Steam didn't open";
            note.ForeColor = Theme.Warn;
            MessageBox.Show(this, "Couldn't open Steam: " + e.Message + "\n\nIs Steam installed?", "ScreenOff", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // Shows whether each program is in a Steam library, and gives found entries their tile pictures.
    void ShowGuide()
    {
        Settings.GuideSeen = true; Settings.Save();
        if (GuideDialog.Ask(this, scale) != DialogResult.OK) return;
        settingsNav.Checked = true;
        settings.ScrollControlIntoView(steamCard);
        // Pulse the card's border for 3 s so it's clear where to click.
        var started = DateTime.Now;
        var pulse = new Timer { Interval = 40 };
        pulse.Tick += delegate
        {
            double t = (DateTime.Now - started).TotalSeconds;
            steamCard.Glow = t >= 3 ? 0 : (float)(0.55 + 0.45 * Math.Cos(t * 2 * Math.PI));
            steamCard.Invalidate();
            if (t >= 3) pulse.Dispose();
        };
        pulse.Start();
    }

    void RefreshSteam()
    {
        ShowSteam(steamNote, InSteam(Application.ExecutablePath));
        ShowSteam(toggleNote, File.Exists(App.ToggleExe) ? InSteam(App.ToggleExe) : 0);
    }

    // where: 0 not in Steam, 1 added from this folder, 2 added from another folder (moved since).
    static void ShowSteam(Label note, int where)
    {
        if (where == 0 && note.ForeColor == Theme.Ink) return; // "Path copied" stays until the entry turns up
        note.Text = where == 2 ? "Steam has an old location: add it again" : where == 1 ? "In your Steam library" : "Not in Steam yet";
        note.ForeColor = where == 2 ? Theme.Warn : Theme.Muted;
    }

    static int InSteam(string exe)
    {
        var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        var users = steam == null ? null : Path.Combine(steam, "userdata");
        if (users == null || !Directory.Exists(users)) return 0;
        int where = 0;
        foreach (var user in Directory.GetDirectories(users))
        {
            var config = Path.Combine(user, "config");
            var file = Path.Combine(config, "shortcuts.vdf");
            uint id;
            string saved = null;
            try { id = File.Exists(file) ? SteamArt.FindAppId(File.ReadAllBytes(file), Path.GetFileName(exe), out saved) : 0; }
            catch (IOException) { continue; } // Steam is writing it; the next refresh reads it
            if (id == 0) continue;
            SteamArt.Save(Path.Combine(config, "grid"), id, Color.FromArgb(255, Color.FromArgb(Settings.Accent)));
            bool here = saved != null && string.Equals(saved.Trim().Trim('"'), exe, StringComparison.OrdinalIgnoreCase);
            if (here) return 1;
            where = 2;
        }
        return where;
    }

    void BackHome()
    {
        if (!backHome) return;
        backHome = false;
        homeNav.Checked = true;
    }

    void SaveScale()
    {
        Settings.Save();
        scaleNote.Text = !isOff ? ScaleNote : app.ApplyScale() ? "Applied"
            : VirtualDisplay.MaxScale > 0 && Settings.Scale > VirtualDisplay.MaxScale ? "Too big. Largest here is " + VirtualDisplay.MaxScale + "%"
            : "Windows refused this size";
        scaleNote.ForeColor = scaleNote.Text == "Applied" ? Theme.Muted : Theme.Warn; // warn colour only for problems and the experimental note
    }

    void ShowPage(Panel page)
    {
        backHome = false; // picking a page by hand cancels the trip back
        CaptureKeys(false);
        CapturePad(false);
        foreach (var fold in foldAll) fold(); // every page starts at the normal window height
        home.Visible = page == home;
        settings.Visible = page == settings;
        auto.Visible = page == auto;
        page.AutoScrollPosition = Point.Empty; // every page opens at its top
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
        if (!on) BackHome();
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
        if (!Hotkey.Valid(mods, (int)key)) { ShowShortcut(Hotkey.Text(mods, (int)key) + " won't work: add Ctrl or Alt", true); return; }
        bool back = backHome;
        backHome = false; // decide after Apply: a refused shortcut keeps Settings open with its warning
        CaptureKeys(false);
        if (Apply(mods, (int)key)) { backHome = back; BackHome(); }
    }

    bool Apply(int mods, int key)
    {
        var error = app.SetHotkey(mods, key);
        SetState(isOff);
        ShowShortcut(error == null ? null : "Not changed: " + Hotkey.Text(mods, key) + " is in use.", error != null);
        if (error != null)
            MessageBox.Show(this, error + "\n\nYour shortcut is still " + App.HotkeyText + ".", "Shortcut already in use",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return error == null;
    }

    protected override void OnDeactivate(EventArgs e) { CaptureKeys(false); base.OnDeactivate(e); }

    // ---------- driver ----------
    void InstallDownload()
    {
        if (App.Confirm("Download and install the virtual display driver (version " + Driver.PinnedVersion + ")?\n\n"
            + "Windows will ask for administrator permission. The driver's signing certificate (sudovda@su.mk) is added to "
            + "Windows' trusted list, so your PC will also trust other software signed with it."))
            RunDriver("/driver install");
    }

    void InstallBrowse(bool reset = false)
    {
        using (var dialog = new OpenFileDialog { Title = "Pick a virtual display driver (.zip, or SudoVDA.inf from an unzipped folder)", Filter = "Virtual display driver (*.zip;*.inf)|*.zip;*.inf" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var cert = Driver.Certificate(dialog.FileName);
                if (App.Confirm("Install the virtual display driver from:\n" + dialog.FileName + "\n\nIts installer runs with administrator permission, "
                    + "and its signing certificate (" + cert.Subject + ") is added to Windows' trusted list. "
                    + "Only continue if you trust where this file came from."))
                    RunDriver("/driver " + (reset ? "reset" : "install") + " \"" + dialog.FileName + "\" " + cert.Thumbprint);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "ScreenOff", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    // Remove + fresh install in one elevated run; a failed download falls back to picking the file.
    void ResetDriver()
    {
        if (App.Confirm("Reset the virtual display driver?\n\n"
            + "ScreenOff downloads a fresh copy of the recommended version (" + Driver.PinnedVersion + "), removes the current driver, then installs the fresh copy. "
            + "Windows will ask for administrator rights."))
            RunDriver("/driver reset", code =>
            {
                if (code == Driver.DownloadFailed && App.Confirm("The download failed, so nothing was changed. Pick a driver file you already have instead?"))
                    InstallBrowse(true);
            });
    }

    void DeleteDriver()
    {
        if (App.Confirm("Uninstall the virtual display driver?\n\n"
            + "ScreenOff can then only cover the screen in black (the backlight stays on). Other apps that use this driver stop working too."))
            RunDriver("/driver delete");
    }

    void RunDriver(string arguments, Action<int> done = null)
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
            p.Exited += delegate { app.DriverBusy = false; RefreshStatus(); if (done != null) done(p.ExitCode); };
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
        c.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        return c;
    }

    Label Section(Control page, string text, float y)
    {
        var l = new Label { Text = text, Font = new Font("Segoe UI Semibold", 10f), ForeColor = Theme.Ink };
        Put(page, l, 26, y, 428, 24); // card width: long titles must not wrap
        return l;
    }

    // One setting row: title (+ optional description) on the left, control on the right.
    void Row(Card card, float y, string title, Label description, Control control)
    {
        var t = new Label { Text = title, BackColor = Theme.Panel, ForeColor = Theme.Ink };
        Put(card, t, 18, y + (description == null ? 22 : 13), control is ToggleSwitch ? 330 : 200, 24); // toggles leave room for long titles
        if (description != null)
        {
            description.BackColor = Theme.Panel;
            description.ForeColor = Theme.Muted;
            description.Font = new Font("Segoe UI", 9f);
            description.AutoEllipsis = true;
            description.UseMnemonic = false;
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
            ? NumberDialog.Ask(this, scale, "Custom resolution", "Use the screen size of the device you stream to, for the sharpest picture.",
                new[] { "Width", "Height" }, new[] { Settings.Width > 0 ? Settings.Width : 1920, Settings.Width > 0 ? Settings.Height : 1080 },
                new[] { 640, 360 }, new[] { 7680, 4320 })
            : NumberDialog.Ask(this, scale, "Custom refresh rate", "Use the refresh rate of the device you stream to, for the smoothest picture.",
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
        if (!isOff) modeNote.Text = "Saved. Used next time the screen turns off";
        else modeNote.Text = app.ApplyMode() ? "Applied" : "Saved. Turn the screen on and off again to apply";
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
        ShowHint();
        if (!capturing) ShowShortcut(null, false);
        toggle.Text = off ? "Turn on" : "Turn off";
        toggle.AccessibleName = off ? "Turn laptop screen on" : "Turn laptop screen off";
        toggle.Lit = off;
        toggle.Invalidate();
        art.Off = off;
        ShowScreens();
        if (!off) { modeNote.Text = "Match the device you stream to"; scaleNote.Text = ScaleNote; scaleNote.ForeColor = Theme.Warn; }
        RefreshStatus();
    }

    void ShowHint()
    {
        string hk = App.HotkeyText;
        int cut = hk.LastIndexOf('+');
        hint.Text = "Keyboard:\n" + hk + " turns the laptop screen off.\n"
            + (cut >= 0 ? "Hold " + hk.Substring(0, cut) + ", double-tap " + hk.Substring(cut + 1) + " to turn it on."
                        : "Double-tap " + hk + " to turn it on.")
            + "\n\nController:\n" + Pad.Text(Settings.PadCombo) + ": once = off, twice quickly = on.";
    }

    void RefreshStatus()
    {
        loading = true;
        startup.Checked = AutoStart.Enabled;
        object reg = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\SudoMaker\SudoVDA", "watchdog", null);
        bool wanted = reg is int && (int)reg == 0;
        int? live = app.DriverBusy ? null : VirtualDisplay.LiveWatchdog(); // don't reopen a driver being replaced
        crash.Checked = wanted;
        crash.Enabled = live != null; // nothing to change without the driver
        if (live == null) crashNote.Text = "Install the virtual display driver first";
        else if (wanted == (live == 0)) crashNote.Text = wanted ? "On: stays dark until you reopen ScreenOff" : "Off: the screen comes back after a crash";
        else crashNote.Text = "Restart your PC to apply";
        crashNote.ForeColor = live != null && wanted != (live == 0) ? Theme.Warn : Theme.Muted;
        loading = false;

        RefreshDriver();
    }

    // Driver card, buttons and both status bars. Also runs every 3 s, so an unloaded driver turns the dot red.
    void RefreshDriver()
    {
        string version, inf;
        bool installed = Driver.Installed(out version, out inf);
        bool live = !app.DriverBusy && VirtualDisplay.LiveWatchdog() != null; // don't reopen a driver being replaced
        driverState.Text = app.DriverBusy ? "Working..."
            : !installed ? "Not installed"
            : "Installed: version " + version + (version == Driver.PinnedVersion ? " (recommended)" : " (not tested with ScreenOff)");
        setup.Visible = !installed;
        download.Enabled = browse.Enabled = setupDownload.Enabled = setupBrowse.Enabled = !app.DriverBusy;
        delete.Enabled = resetDriver.Enabled = installed && !app.DriverBusy;

        int level = app.DriverBusy ? 1 : installed && live ? 0 : 2; // 0 green, 1 amber, 2 red
        string text = app.DriverBusy ? "Working on the virtual display driver..."
            : !installed ? "Virtual display driver not installed: the screen is only covered in black"
            : !live ? "Virtual display driver isn't responding"
            : "Virtual display driver ready";
        ShowBar(dotS, textS, fixS, level, text);
        ShowBar(dotH, textH, fixH, level, text);
        homeBar.Visible = level == 2 && installed; // not installed: Home's setup card says so already
    }

    void ShowBar(Label dot, Label text, LinkLabel fix, int level, string message)
    {
        dot.ForeColor = level == 0 ? Theme.Good : level == 1 ? Theme.Warn : Theme.Bad;
        dot.AccessibleName = level == 0 ? "Status: working" : level == 1 ? "Status: busy" : "Status: problem";
        text.Text = message;
        fix.Visible = level == 2;
    }

    // A status card: coloured dot, message, and a "Fix it" link that jumps to the driver card.
    Card Bar(Panel page, float y, out Label dot, out Label text, out LinkLabel fix)
    {
        var bar = AddCard(page, y, 56);
        dot = new Label { Text = "●", BackColor = Theme.Panel, Font = new Font("Segoe UI", 14f), TextAlign = ContentAlignment.MiddleCenter };
        Put(bar, dot, 12, 12, 30, 32);
        text = new Label { BackColor = Theme.Panel, ForeColor = Theme.Ink, Font = new Font("Segoe UI", 9.5f), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        Put(bar, text, 44, 12, 300, 32);
        fix = new LinkLabel { Text = "Fix it", AutoSize = false, BackColor = Theme.Panel, Font = new Font("Segoe UI Semibold", 9.5f),
            LinkColor = Theme.Lit, ActiveLinkColor = Theme.Ink, TextAlign = ContentAlignment.MiddleRight };
        Put(bar, fix, 344, 16, 70, 24);
        fix.LinkClicked += delegate { settingsNav.Checked = true; settings.ScrollControlIntoView(driverCard); };
        return bar;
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
        int dark = Theme.Dark ? 1 : 0, caption = ColorTranslator.ToWin32(Theme.Back);
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);    // dark title bar
        DwmSetWindowAttribute(Handle, 35, ref caption, 4); // title bar matches the window (Windows 11)
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Only hide: the tray and the shortcut keep using this window. Shutdown is the one real close.
        if (e.CloseReason == CloseReason.UserClosing && !Settings.CloseKeeps)
        {
            e.Cancel = true;
            var choice = CloseDialog.Ask(this, scale);
            if (choice == DialogResult.Abort) { BeginInvoke(new Action(delegate { app.ExitApp(false); })); return; }
            if (choice == DialogResult.Cancel) return; // Esc or the dialog's X: the window stays open
        }
        if (e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.ApplicationExitCall) { e.Cancel = true; CapturePad(false); Hide(); Native.Trim(); }
        base.OnFormClosing(e);
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
    [DllImport("dwmapi.dll")] internal static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}

// Shortcut in the Startup folder, launched with /boot so sign-in always starts on the laptop screen.
static class AutoStart
{
    // The standard Run entry: Task Manager lists it under Startup apps and can switch it off.
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    const string Name = "ScreenOff";
    static string OldLink { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "ScreenOff.lnk"); } }
    static string Command { get { return "\"" + Application.ExecutablePath + "\" /boot"; } }

    // On, unless Task Manager switched it off (its byte 0 is odd when disabled).
    public static bool Enabled
    {
        get
        {
            using (var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                if (run == null || run.GetValue(Name) == null) return false;
            using (var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey))
            {
                var state = approved == null ? null : approved.GetValue(Name) as byte[];
                return state == null || state.Length == 0 || (state[0] & 1) == 0;
            }
        }
    }

    public static void Set(bool on)
    {
        try
        {
            using (var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                if (on) run.SetValue(Name, Command); else run.DeleteValue(Name, false);
            using (var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey, true))
                if (approved != null) approved.DeleteValue(Name, false); // clears a Task Manager "Disabled"
        }
        catch { } // the switch shows the real state on the next refresh
    }

    // Older versions used a Startup folder shortcut; move it to the Run entry. Also follows a moved exe.
    public static void Migrate()
    {
        try
        {
            if (File.Exists(OldLink)) { File.Delete(OldLink); Set(true); return; }
            using (var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (run != null && run.GetValue(Name) != null && (string)run.GetValue(Name) != Command) run.SetValue(Name, Command);
        }
        catch { }
    }
}

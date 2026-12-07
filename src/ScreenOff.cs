// ScreenOff: really turn the laptop screen off while Steam Remote Play keeps streaming.
//
// Default shortcut Ctrl+Alt+B (changeable in Settings):
//   once                       -> laptop screen OFF
//   twice quickly   -> laptop screen back ON (a single stray press does nothing)
//
// Screen OFF (needs the SudoVDA virtual display driver by SudoMaker; Settings installs it):
//  - Creates a virtual monitor with the laptop panel's resolution/refresh rate and switches
//    Windows to "second screen only": the panel is truly off, the game runs on the virtual monitor.
//  - Backlight is also set to 0, as a second layer.
//  - Guard: every second, if the laptop panel came back on by itself (Win+P, lid, sleep/resume,
//    driver reset) or the virtual monitor disappeared, it is switched straight back to off.
//  - If ScreenOff is restarted while the screen is off, it picks up the OFF state instead of
//    turning the screen on.
// Windows start: virtual monitors do not survive a reboot, so Windows always starts on the laptop screen.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Name and publisher Windows shows for the exe (Task Manager > Startup apps, file properties).
[assembly: System.Reflection.AssemblyTitle("ScreenOff")]
[assembly: System.Reflection.AssemblyProduct("ScreenOff")]
[assembly: System.Reflection.AssemblyCompany("ScreenOff")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "/driver") { Driver.RunElevated(args); return; }

        // "ScreenOff Toggle.exe" (the Steam library copy) only flips the screen of the running ScreenOff.
        if (Path.GetFileName(Application.ExecutablePath).Equals(App.ToggleName, StringComparison.OrdinalIgnoreCase))
        {
            EventWaitHandle running;
            if (EventWaitHandle.TryOpenExisting(App.ToggleEvent, out running)) running.Set();
            else
            {
                var main = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "ScreenOff.exe");
                // Steam shows the tile as Running while anything it started is alive, so Explorer starts ScreenOff.
                // Explorer passes no arguments: this event, held until ScreenOff is up, means "start with the screen off".
                if (File.Exists(main))
                    using (new EventWaitHandle(false, EventResetMode.ManualReset, App.StartOffEvent))
                    {
                        System.Diagnostics.Process.Start("explorer.exe", "\"" + main + "\"");
                        for (int i = 0; i < 150 && !EventWaitHandle.TryOpenExisting(App.ToggleEvent, out running); i++) Thread.Sleep(100);
                    }
            }
            return;
        }

        bool created;
        using (var mutex = new Mutex(true, "SteamRemotePlayScreenOff", out created))
        {
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "SteamRemotePlayScreenOffShow");
            if (!created) { show.Set(); return; } // already running: ask it to show its window
            Native.SetProcessDPIAware();
            Settings.Load();
            Application.EnableVisualStyles();
            EventWaitHandle startOff;
            Application.Run(new App(Array.IndexOf(args, "/boot") >= 0, show, EventWaitHandle.TryOpenExisting(App.StartOffEvent, out startOff)));
        }
    }
}

class App : ApplicationContext
{
    const int DOUBLE_PRESS_MS = 1500;

    static readonly string SaveFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ScreenOff_brightness.txt");

    readonly HotkeyWindow hotkeyWindow;
    readonly NotifyIcon tray;
    readonly List<Blackout> overlays = new List<Blackout>();
    readonly System.Windows.Forms.Timer guardTimer = new System.Windows.Forms.Timer();
    readonly System.Windows.Forms.Timer triggerTimer = new System.Windows.Forms.Timer(), padTimer = new System.Windows.Forms.Timer();
    bool padWasDown;
    Countdown countdown; // the warning before the screen turns off
    // Home timers: when the screen turns off or on by itself. MinValue = not running.
    public DateTime OffAt = DateTime.MinValue, OnAt = DateTime.MinValue;
    static readonly object brightnessLock = new object(); // brightness runs in the background (WMI is slow), one change at a time
    public Action<long> PadCapture; // set while Settings records a new combo: gets the held buttons instead
    bool isOff, usingVirtual, busy;
    bool laptopDark = true; // zero the laptop brightness while off; false when the laptop screen is set to stay on
    public bool DriverBusy; // the screen must not switch while the driver is being replaced
    public bool IsOff { get { return isOff; } }
    public static string HotkeyText { get { return Hotkey.Text(Settings.HotMods, Settings.HotKey); } }
    DateTime lastPress = DateTime.MinValue;
    readonly MainWindow window;

    public const string ToggleName = "ScreenOff Toggle.exe", ToggleEvent = "SteamRemotePlayScreenOffToggle", StartOffEvent = "SteamRemotePlayScreenOffStartOff";
    public static string ToggleExe { get { return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), ToggleName); } }

    // Copies this exe as the toggle program (made = true), or refreshes an existing copy after an update.
    public static bool UpdateToggleExe(bool make)
    {
        try
        {
            var me = new FileInfo(Application.ExecutablePath);
            var copy = new FileInfo(ToggleExe);
            if (!copy.Exists && !make) return false;
            if (!copy.Exists || copy.Length != me.Length || copy.LastWriteTimeUtc != me.LastWriteTimeUtc) me.CopyTo(copy.FullName, true);
            return true;
        }
        catch (IOException) { return false; } // running right now, or the folder is read-only
        catch (UnauthorizedAccessException) { return false; }
    }

    public App(bool boot, EventWaitHandle show, bool off = false)
    {
        Theme.Apply();
        window = new MainWindow(this);
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open ScreenOff", null, delegate { window.Reveal(); });
        var offItem = menu.Items.Add("Turn laptop screen off", null, delegate { if (!isOff) TurnOff(); });
        var onItem = menu.Items.Add("Turn laptop screen on...", null, delegate { if (isOff && Confirm("Turn the laptop screen back ON?")) TurnOn(); });
        menu.Opening += delegate { offItem.Enabled = !isOff; onItem.Enabled = isOff; }; // only the action that does something
        menu.Items.Add("Exit", null, delegate { ExitApp(); });

        tray = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
                        ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += delegate { window.Reveal(); };

        AutoStart.Migrate();
        hotkeyWindow = new HotkeyWindow(OnHotkey);
        UpdateTrayText();
        if (!RegisterHotkey())
            MessageBox.Show(HotkeyText + " is already used by another program. Pick another shortcut in Settings.", "ScreenOff");

        guardTimer.Interval = 1000;
        guardTimer.Tick += delegate { Guard(); };
        triggerTimer.Interval = 1000;
        triggerTimer.Tick += delegate { CheckTriggers(); };
        triggerTimer.Start();
        padTimer.Interval = 50;
        padTimer.Tick += delegate { CheckPad(); };
        padTimer.Start();

        // Shutdown/restart/sign-out: leave Windows on the laptop screen. SessionEnded (not SessionEnding),
        // so a cancelled shutdown doesn't reveal the screen.
        // System theme: follow Windows switching between light and dark.
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += delegate
        {
            window.BeginInvoke(new Action(delegate { if (Settings.ThemeMode == 0) window.ApplyTheme(); }));
        };
        Microsoft.Win32.SystemEvents.SessionEnded += delegate { TurnOnAndWait(); };

        // Launched at Windows sign-in: always the laptop screen, even after a power cut or fast startup.
        if (boot && VirtualDisplay.Open()) VirtualDisplay.SwitchBack();

        // Restarted while the screen was off? Stay off.
        if (VirtualDisplay.Open() && VirtualDisplay.VirtualAttached() && !VirtualDisplay.OffScreensLit())
        {
            VirtualDisplay.StartPing();
            usingVirtual = true;
            isOff = true;
            guardTimer.Start();
        }
        else
        {
            if (Screens.Saved && VirtualDisplay.Open()) VirtualDisplay.SwitchBack(); // left half-off by a crash: put the layout back
            RestoreSavedBrightness();
            tray.ShowBalloonTip(3000, "ScreenOff is running in the tray",
                "Press " + HotkeyText + " to turn the laptop screen off, twice quickly to turn it on. Double-click this icon for settings.", ToolTipIcon.Info);
        }

        window.SetState(isOff);
        var handle = window.Handle; // needed for BeginInvoke before the window is first shown
        ThreadPool.RegisterWaitForSingleObject(show, delegate { window.BeginInvoke(new Action(window.Reveal)); }, null, -1, false);
        // The Steam toggle tile: a launch is deliberate, so no double press or confirm.
        var toggle = new EventWaitHandle(false, EventResetMode.AutoReset, ToggleEvent);
        ThreadPool.RegisterWaitForSingleObject(toggle, delegate { window.BeginInvoke(new Action(ToggleFromSteam)); }, null, -1, false);
        UpdateToggleExe(false);
        if (isOff) ArmOnTimer(); else ArmRepeat();
        if (off) { if (!isOff) TurnOff(); return; } // started by the toggle tile: only ever turns off
        if (!boot) window.Reveal(); // stay in the tray at Windows sign-in
        else Native.Trim();
    }

    public static bool Confirm(string text)
    {
        return MessageBox.Show(text, "ScreenOff", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    bool RegisterHotkey()
    {
        // MOD_NOREPEAT: holding the keys down must not count as a double press.
        return Native.RegisterHotKey(hotkeyWindow.Handle, 1, (uint)Settings.HotMods | Native.MOD_NOREPEAT, (uint)Settings.HotKey);
    }

    // While the user is typing a new shortcut, the current one must not fire.
    public void PauseHotkey(bool pause)
    {
        Native.UnregisterHotKey(hotkeyWindow.Handle, 1);
        if (!pause) RegisterHotkey();
    }

    // Null on success; otherwise why it can't be used (the old shortcut stays).
    public string SetHotkey(int mods, int key)
    {
        if (mods != Settings.HotMods || key != Settings.HotKey)
        {
            var conflict = Hotkey.Conflict(mods, key);
            if (conflict != null) return conflict;
        }
        int oldMods = Settings.HotMods, oldKey = Settings.HotKey;
        Native.UnregisterHotKey(hotkeyWindow.Handle, 1);
        Settings.HotMods = mods; Settings.HotKey = key;
        if (!RegisterHotkey())
        {
            Settings.HotMods = oldMods; Settings.HotKey = oldKey;
            RegisterHotkey();
            return Hotkey.Text(mods, key) + " is already used by Windows or another app. Pick another shortcut.";
        }
        Settings.Save();
        UpdateTrayText();
        return null;
    }

    void UpdateTrayText()
    {
        var text = "ScreenOff: " + HotkeyText + " once = screen off, twice = on";
        tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
    }

    public void ToggleFromWindow()
    {
        if (busy || DriverBusy) return;
        if (!isOff) TurnOff();
        else if (Confirm("Turn the laptop screen back ON?")) TurnOn();
    }

    // Optional warning (1 to 60 s) with Cancel, so a game started just to check something doesn't blank the screen.
    void WarnThenOff(string title)
    {
        countdown = new Countdown(title, Settings.WarnSecs, delegate { countdown = null; if (!isOff && !busy && !DriverBusy) TurnOff(); },
            delegate { countdown = null; if (!isOff) ArmRepeat(); });
        countdown.Show();
    }

    void ToggleFromSteam()
    {
        if (busy || DriverBusy) return;
        if (!isOff) TurnOff(); else TurnOn();
    }

    public bool ApplyMode() { return isOff && usingVirtual && VirtualDisplay.ApplyMode(); }
    public bool ApplyScale() { return isOff && usingVirtual && VirtualDisplay.ApplyScale(); }

    void OnHotkey()
    {
        if (busy || DriverBusy) return;
        if (!isOff)
        {
            if (countdown != null) countdown.Close(); // pressed again during the warning: cancel (works from a controller too)
            else if (Settings.Warn) WarnThenOff("Shortcut pressed");
            else TurnOff();
            return;
        }

        // Turning ON needs two presses within DOUBLE_PRESS_MS, so one stray press can't reveal the screen.
        var now = DateTime.Now;
        if ((now - lastPress).TotalMilliseconds <= DOUBLE_PRESS_MS)
        {
            lastPress = DateTime.MinValue;
            TurnOn();
        }
        else lastPress = now;
    }

    // Steam Remote Play and the chosen app. Both are read every second even when switched off, so
    // switching them on later doesn't act on old events.
    void CheckTriggers()
    {
        int stream = SteamLog.Poll();
        string appStarted = AppWatch.Started(Settings.TriggerApp);
        if (busy || DriverBusy) return;
        if (!isOff && stream > 0 && Settings.StreamOff) TurnOff();
        else if (!isOff && appStarted != null && Settings.AppOff && !Settings.Warn) TurnOff();
        else if (!isOff && appStarted != null && Settings.AppOff && countdown == null) WarnThenOff(appStarted + " started");
        else if (isOff && stream < 0 && Settings.StreamOn) TurnOn(false);
        else if (!isOff && OffAt != DateTime.MinValue && DateTime.Now >= OffAt)
        {
            OffAt = DateTime.MinValue;
            if (!Settings.Warn) TurnOff();
            else if (countdown == null) WarnThenOff("Timer finished");
        }
        else if (isOff && OnAt != DateTime.MinValue && DateTime.Now >= OnAt) TurnOn(false);
        window.ShowTimers();
    }

    // Home's off timer. Start runs it once; Repeat runs it again every time the screen comes back on.
    public void StartOffTimer(bool start)
    {
        OffAt = start && !isOff ? DateTime.Now.AddSeconds(Settings.OffAfter) : DateTime.MinValue;
        window.ShowTimers();
    }

    public void ArmRepeat()
    {
        if (Settings.OffRepeat && !isOff) OffAt = DateTime.Now.AddSeconds(Math.Max(Settings.RepeatMin, Settings.OffAfter));
        window.ShowTimers();
    }

    public void ArmOnTimer()
    {
        OnAt = isOff && Settings.OnAfterOn ? DateTime.Now.AddSeconds(Settings.OnAfter) : DateTime.MinValue;
        window.ShowTimers();
    }

    // The controller combo acts like the keyboard shortcut: once = off, twice quickly = on.
    void CheckPad()
    {
        long held = Pad.Buttons();
        if (PadCapture != null) { PadCapture(held); padWasDown = true; return; }
        bool down = (held & Settings.PadCombo) == Settings.PadCombo;
        if (down && !padWasDown) OnHotkey();
        padWasDown = down;
    }

    void TurnOff()
    {
        if (DriverBusy) return;
        if (countdown != null) countdown.Close(); // already turning off another way
        busy = true;
        try
        {
            // Quick off: black at once on the screens that go dark (hidden from the stream); Windows' display switch finishes behind it.
            if (Settings.QuickOff) { BlackoutOn(); foreach (var o in overlays) o.Update(); }
            laptopDark = Screens.LaptopGoesDark();
            if (laptopDark) InBackground(SaveAndZeroBrightness);
            string error;
            if (VirtualDisplay.SwitchTo(out error))
            {
                usingVirtual = true;
                BlackoutOff();
            }
            else
            {
                tray.ShowBalloonTip(4000, "Screen covered in black instead", "The virtual display didn't start (" + error + "). Open ScreenOff > Settings and use Reset to fix it.", ToolTipIcon.Warning);
                if (overlays.Count == 0) BlackoutOn();
                usingVirtual = false;
            }
            isOff = true;
            OffAt = DateTime.MinValue;
            ArmOnTimer();
            window.SetState(true);
            guardTimer.Start();
        }
        finally { busy = false; }
    }

    // manual: turned on by you (shortcut, controller, button, tray, Steam tile), which also stops Repeat.
    // Only the on-timer and Remote Play stopping pass false.
    public void TurnOn(bool manual = true)
    {
        if (manual && Settings.OffRepeat) { Settings.OffRepeat = false; window.RepeatStopped(); }
        busy = true;
        try
        {
            guardTimer.Stop();
            if (usingVirtual) VirtualDisplay.SwitchBack();
            else BlackoutOff();
            InBackground(RestoreSavedBrightness);
            isOff = false;
            OnAt = DateTime.MinValue;
            window.SetState(false);
            ArmRepeat();
        }
        finally { busy = false; }
    }

    // Runs every second while the screen is off: put it back to off if anything turned it on.
    void Guard()
    {
        if (!isOff || busy) return;
        busy = true;
        try
        {
            if (usingVirtual)
            {
                if (VirtualDisplay.OffScreensLit() || !VirtualDisplay.VirtualAttached())
                {
                    if (laptopDark) InBackground(SaveAndZeroBrightness);
                    string error;
                    VirtualDisplay.SwitchTo(out error);
                }
            }
            else
            {
                foreach (var o in overlays) o.KeepOnTop();
            }
        }
        finally { busy = false; }
    }

    // ---------- brightness ----------
    static void SaveAndZeroBrightness()
    {
        int? current = Brightness.Get();
        try
        {
            if (current.HasValue && current.Value > 0 && !File.Exists(SaveFile))
                File.WriteAllText(SaveFile, current.Value.ToString());
        }
        catch { }
        if (File.Exists(SaveFile)) Brightness.Set(0); // never left at 0 without a value to bring back
    }

    static void InBackground(Action brightness)
    {
        ThreadPool.QueueUserWorkItem(delegate { lock (brightnessLock) brightness(); });
    }

    // Exit and sign-out can't wait for the background: bring brightness back before the process ends.
    void TurnOnAndWait()
    {
        if (isOff) TurnOn();
        lock (brightnessLock) RestoreSavedBrightness();
    }

    static void RestoreSavedBrightness()
    {
        try
        {
            if (!File.Exists(SaveFile)) return;
            int value;
            if (int.TryParse(File.ReadAllText(SaveFile).Trim(), out value))
                Brightness.Set(Math.Max(value, 10));
            File.Delete(SaveFile);
        }
        catch { }
    }

    // ---------- fallback mode (no virtual display driver) ----------
    void BlackoutOn()
    {
        var all = Monitors.Active(VirtualDisplay.VirtualAdapterName);
        foreach (var screen in Screen.AllScreens)
        {
            var m = all.Find(x => x.GdiName == screen.DeviceName);
            if (all.Count >= 2 && m != null && !Screens.TurnsOff(m, all)) continue; // 2+ screens: only the marked ones

            var o = new Blackout(screen.Bounds);
            o.Show();
            if (!o.ExcludedFromCapture) { o.Close(); break; }
            overlays.Add(o);
        }
    }

    void BlackoutOff()
    {
        foreach (var o in overlays) o.Close();
        overlays.Clear();
    }

    // ask: false when the window's X already asked. Exiting always puts the laptop screen back on.
    public void ExitApp(bool ask = true)
    {
        if (ask && isOff && !Confirm("Exiting turns the laptop screen back ON. Exit anyway?")) return;
        TurnOnAndWait();
        window.KeepPlace(); // after the screen is back on, so it is the real desktop's place
        Native.UnregisterHotKey(hotkeyWindow.Handle, 1);
        hotkeyWindow.DestroyHandle();
        tray.Visible = false;
        tray.Dispose();
        ExitThread();
    }
}

// Talks to the SudoVDA virtual display driver (interface from SudoMaker/SudoVDA sudovda-ioctl.h).
static class VirtualDisplay
{
    static readonly Guid InterfaceGuid = new Guid("e5bcc234-1e0c-418a-a0d4-ef8b7501414d");
    static readonly Guid MonitorGuid = new Guid("5c4e0f2a-3b1d-4e8a-9f6b-2d7c1a9e5f30"); // fixed, so Windows remembers its settings
    public const string VirtualAdapterName = "SudoMaker Virtual Display Adapter";
    const uint IOCTL_ADD = (0x22u << 16) | (0x800u << 2);
    const uint IOCTL_REMOVE = (0x22u << 16) | (0x801u << 2);
    const uint IOCTL_PING = (0x22u << 16) | (0x888u << 2);
    const uint IOCTL_GET_WATCHDOG = (0x22u << 16) | (0x803u << 2);

    static IntPtr handle = IntPtr.Zero;
    static System.Threading.Timer pinger;
    static int modeW, modeH, modeHz;

    public static bool Open()
    {
        if (handle != IntPtr.Zero) return true;
        try
        {
            Guid g = InterfaceGuid;
            uint len;
            if (Native.CM_Get_Device_Interface_List_SizeW(out len, ref g, IntPtr.Zero, 0) != 0 || len < 2) return false;
            var buf = new char[len];
            if (Native.CM_Get_Device_Interface_ListW(ref g, IntPtr.Zero, buf, len, 0) != 0) return false;
            string path = new string(buf).Split('\0')[0];
            if (path.Length == 0) return false;
            IntPtr h = Native.CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (h == new IntPtr(-1)) return false;
            handle = h;
            return true;
        }
        catch { return false; }
    }

    static bool Ioctl(uint code, byte[] input, byte[] output)
    {
        int ret;
        return Native.DeviceIoControl(handle, code, input, input == null ? 0 : input.Length,
            output, output == null ? 0 : output.Length, out ret, IntPtr.Zero);
    }

    // Lets go of the driver so it can be replaced or deleted.
    public static void Close()
    {
        if (pinger != null) { pinger.Dispose(); pinger = null; }
        if (handle != IntPtr.Zero) { Native.CloseHandle(handle); handle = IntPtr.Zero; }
    }

    // Keeps the driver's watchdog from removing the virtual monitor while ScreenOff runs.
    public static void StartPing()
    {
        if (pinger == null)
            pinger = new System.Threading.Timer(delegate { Ioctl(IOCTL_PING, null, null); }, null, 0, 1000);
    }

    // Which outputs are currently showing the desktop.
    static void Attached(out bool internalOn, out bool virtualOn)
    {
        internalOn = false; virtualOn = false;
        for (uint i = 0; ; i++)
        {
            var d = new Native.DISPLAY_DEVICE();
            d.cb = Marshal.SizeOf(d);
            if (!Native.EnumDisplayDevicesW(null, i, ref d, 0)) break;
            if ((d.StateFlags & 1) == 0) continue; // not attached to desktop
            if (d.DeviceString == VirtualAdapterName) virtualOn = true; else internalOn = true;
        }
    }
    public static bool InternalAttached() { bool i, v; Attached(out i, out v); return i; }
    // Is any screen that should be dark showing the desktop? With 2+ screens only the marked ones count.
    public static bool OffScreensLit() { return Screens.Saved ? Monitors.AnyActive(Screens.OffIds(), VirtualAdapterName) : InternalAttached(); }
    public static bool VirtualAttached() { bool i, v; Attached(out i, out v); return v; }

    public static bool SwitchTo(out string error)
    {
        error = null;
        if (!Open()) { error = "driver not found"; return false; }
        StartPing();
        // 2+ screens: remember the layout before the virtual monitor joins it, so Turn on puts back exactly this.
        if (!Screens.Saved && Monitors.Active(VirtualAdapterName).Count >= 2) Screens.Save();

        if (!VirtualAttached())
        {
            // Same resolution and refresh rate as the laptop panel, so games don't change mode.
            if (modeW == 0 || InternalAttached())
            {
                modeW = 1920; modeH = 1080; modeHz = 60;
                var dm = new Native.DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
                if (Native.EnumDisplaySettingsW(null, -1, ref dm) && dm.dmPelsWidth > 0)
                {
                    modeW = dm.dmPelsWidth; modeH = dm.dmPelsHeight;
                    if (dm.dmDisplayFrequency > 1) modeHz = dm.dmDisplayFrequency;
                }
            }

            // VIRTUAL_DISPLAY_ADD_PARAMS: UINT W, H, Refresh; GUID; CHAR Name[14]; CHAR Serial[14]
            var p = new byte[56];
            int w, h, hz;
            Desired(out w, out h, out hz);
            BitConverter.GetBytes((uint)w).CopyTo(p, 0);
            BitConverter.GetBytes((uint)h).CopyTo(p, 4);
            BitConverter.GetBytes((uint)hz).CopyTo(p, 8);
            MonitorGuid.ToByteArray().CopyTo(p, 12);
            System.Text.Encoding.ASCII.GetBytes("ScreenOff").CopyTo(p, 28);
            System.Text.Encoding.ASCII.GetBytes("SO0001").CopyTo(p, 42);

            if (!Ioctl(IOCTL_ADD, p, new byte[12]))
            {
                // Maybe ours still exists but is inactive: remove and add again.
                Ioctl(IOCTL_REMOVE, MonitorGuid.ToByteArray(), null);
                if (!Ioctl(IOCTL_ADD, p, new byte[12]))
                { error = "could not create virtual display (error " + Marshal.GetLastWin32Error() + ")"; return false; }
            }
            for (int i = 0; i < 200 && !VirtualAttached(); i++) Thread.Sleep(20);
        }

        if (Screens.Saved)
        {
            // Marked screens off, the virtual monitor becomes the main one, the others stay on beside it.
            if (!Monitors.TurnOff(Screens.OffIds(), VirtualAdapterName))
            {
                SwitchBack(); // put every screen back before the black cover takes over
                error = "could not turn off the chosen screens";
                return false;
            }
        }
        else
        {
            // "Second screen only": the laptop panel turns off, the virtual monitor stays on.
            int r = Native.SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, Native.SDC_APPLY | Native.SDC_TOPOLOGY_EXTERNAL);
            if (r != 0 || InternalAttached())
            {
                error = "could not switch displays (error " + r + ")";
                return false;
            }
        }
        ApplyMode(); // Windows may restore an older remembered mode for this monitor
        ApplyScale();
        return true;
    }

    // Resolution chosen in the window; 0 means "same as the laptop panel".
    static void Desired(out int w, out int h, out int hz)
    {
        w = Settings.Width > 0 ? Settings.Width : modeW;
        h = Settings.Width > 0 ? Settings.Height : modeH;
        hz = Settings.Hz > 0 ? Settings.Hz : modeHz;
    }

    // Changes the active virtual monitor's mode in place, so the laptop panel never lights up.
    // False when the driver doesn't list that mode (it then applies on the next screen-off).
    public static bool ApplyMode()
    {
        int w, h, hz;
        Desired(out w, out h, out hz);
        string name = VirtualDeviceName();
        if (w == 0 || name == null) return false; // w == 0: ScreenOff restarted while off, laptop mode unknown
        var dm = new Native.DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
        dm.dmFields = 0x80000 | 0x100000 | 0x400000; // width, height, frequency
        dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmDisplayFrequency = hz;
        var now = new Native.DEVMODE();
        now.dmSize = dm.dmSize;
        // Already right: a second mode change would only cost another flicker and wait.
        if (Native.EnumDisplaySettingsW(name, -1, ref now) && now.dmPelsWidth == w && now.dmPelsHeight == h && now.dmDisplayFrequency == hz) return true;
        return Native.ChangeDisplaySettingsExW(name, ref dm, IntPtr.Zero, 1 /*CDS_UPDATEREGISTRY*/, IntPtr.Zero) == 0;
    }

    // GDI name (\\.\DISPLAYn) of the virtual monitor while it shows the desktop.
    static string VirtualDeviceName()
    {
        for (uint i = 0; ; i++)
        {
            var d = new Native.DISPLAY_DEVICE();
            d.cb = Marshal.SizeOf(d);
            if (!Native.EnumDisplayDevicesW(null, i, ref d, 0)) return null;
            if ((d.StateFlags & 1) != 0 && d.DeviceString == VirtualAdapterName) return d.DeviceName;
        }
    }

    // Windows' scale steps, in percent. The DPI calls count in steps away from the recommended one.
    public static readonly int[] ScaleSteps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
    public static int MaxScale; // largest percent Windows allowed at the last apply, 0 = unknown

    // Sets the virtual monitor's scale (Settings.Scale percent, 0 = Windows default). Laptop screen untouched.
    // shortcut: undocumented DisplayConfig types -3/-4, the ones Windows Settings uses; switch if Windows ships a public API.
    public static bool ApplyScale()
    {
        var source = VirtualSource();
        if (source == null) return false;
        var get = Packet(-3, 32, source); // DPI scale: min, current, max steps from recommended
        if (Native.DisplayConfigGetDeviceInfo(get) != 0) return false;
        int min = BitConverter.ToInt32(get, 20), max = BitConverter.ToInt32(get, 28);
        int top = Math.Abs(min) + max;
        MaxScale = top >= 0 && top < ScaleSteps.Length ? ScaleSteps[top] : 0;
        int rel = ScaleStep(Settings.Scale, min, max);
        if (rel == int.MinValue) return false;
        if (BitConverter.ToInt32(get, 24) == rel) return true; // already this scale
        var set = Packet(-4, 24, source);
        Buffer.BlockCopy(BitConverter.GetBytes(rel), 0, set, 20, 4);
        return Native.DisplayConfigSetDeviceInfo(set) == 0;
    }

    // Steps from the recommended scale, or int.MinValue when Windows does not allow that percent here.
    public static int ScaleStep(int percent, int min, int max)
    {
        if (percent == 0) return 0;
        int rel = Array.IndexOf(ScaleSteps, percent) - Math.Abs(min); // the recommended step sits |min| steps above 100%
        return Array.IndexOf(ScaleSteps, percent) < 0 || rel < min || rel > max ? int.MinValue : rel;
    }

    // Header of a DisplayConfig packet: type, size, then the adapter id and source id (12 bytes).
    static byte[] Packet(int type, int size, byte[] source)
    {
        var p = new byte[size];
        Buffer.BlockCopy(BitConverter.GetBytes(type), 0, p, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(size), 0, p, 4, 4);
        Buffer.BlockCopy(source, 0, p, 8, 12);
        return p;
    }

    // Adapter id + source id of the active path that drives the virtual monitor.
    static byte[] VirtualSource()
    {
        string name = VirtualDeviceName();
        uint paths, modes;
        if (name == null || Native.GetDisplayConfigBufferSizes(2 /*QDC_ONLY_ACTIVE_PATHS*/, out paths, out modes) != 0) return null;
        var p = new byte[paths * 72];
        var m = new byte[modes * 64];
        if (Native.QueryDisplayConfig(2, ref paths, p, ref modes, m, IntPtr.Zero) != 0) return null;
        for (int i = 0; i < paths; i++)
        {
            var source = new byte[12];
            Buffer.BlockCopy(p, i * 72, source, 0, 12);
            var info = Packet(1 /*GET_SOURCE_NAME*/, 84, source);
            if (Native.DisplayConfigGetDeviceInfo(info) != 0) continue;
            string gdi = System.Text.Encoding.Unicode.GetString(info, 20, 64);
            if (gdi.Substring(0, Math.Max(0, gdi.IndexOf('\0'))) == name) return source;
        }
        return null;
    }

    // The watchdog timeout the driver is running with now (0 = crash protection active). Null if unknown.
    public static int? LiveWatchdog()
    {
        if (!Open()) return null;
        var o = new byte[8];
        return Ioctl(IOCTL_GET_WATCHDOG, null, o) ? (int?)BitConverter.ToInt32(o, 0) : null;
    }

    public static void SwitchBack()
    {
        if (!Screens.Restore())
            Native.SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, Native.SDC_APPLY | Native.SDC_TOPOLOGY_INTERNAL);
        Ioctl(IOCTL_REMOVE, MonitorGuid.ToByteArray(), null);
    }
}

// With 2+ screens: which ones obey Turn off, and the layout to put back. One screen never touches this.
static class Screens
{
    // On disk, so ScreenOff restarted (or crashed) while off can still put the layout back.
    static readonly string LayoutFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenOff_layout.bin");
    static List<string> offIds; // the choice made when the screens went off

    public static bool Saved { get { return File.Exists(LayoutFile); } }

    // Default: the built-in screen turns off, other screens stay on; with no built-in screen (a desktop) all turn off.
    public static bool TurnsOff(MonitorInfo m, List<MonitorInfo> all)
    {
        bool off;
        if (Settings.MonOff.TryGetValue(m.Id, out off)) return off;
        return m.BuiltIn || !all.Exists(x => x.BuiltIn);
    }

    public static string Name(MonitorInfo m)
    {
        string name;
        return Settings.MonName.TryGetValue(m.Id, out name) ? name : m.Name;
    }

    // Saves the layout and pins down today's choice (off screens disappear from the list once they are off).
    public static void Save()
    {
        var all = Monitors.Active(VirtualDisplay.VirtualAdapterName);
        var layout = Monitors.Capture();
        if (layout == null) return;
        foreach (var m in all) Settings.MonOff[m.Id] = TurnsOff(m, all);
        Settings.Save();
        offIds = null;
        try { File.WriteAllBytes(LayoutFile, layout); } catch { }
    }

    public static List<string> OffIds()
    {
        if (offIds == null)
        {
            offIds = new List<string>();
            foreach (var kv in Settings.MonOff) if (kv.Value) offIds.Add(kv.Key);
        }
        return offIds;
    }

    // Will the laptop screen go dark? Its brightness is only zeroed then. Call while the screens are still on.
    public static bool LaptopGoesDark()
    {
        var all = Monitors.Active(VirtualDisplay.VirtualAdapterName);
        return all.Count < 2 || all.Exists(m => m.BuiltIn && TurnsOff(m, all));
    }

    // Puts the saved layout back. False when there was none (one screen) or Windows refused.
    public static bool Restore()
    {
        if (!Saved) return false;
        byte[] layout = null;
        try { layout = File.ReadAllBytes(LayoutFile); } catch { }
        bool ok = Monitors.Restore(layout);
        try { File.Delete(LayoutFile); } catch { }
        offIds = null;
        return ok;
    }
}

// Saved choices: virtual monitor mode and accent colour. Plain key=value file.
static class Settings
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScreenOff_settings.txt");
    public static int Width, Height, Hz;       // 0 = same as the laptop panel
    public static int Accent = 0xFFD65A;
    public static int HotMods = Hotkey.DefaultMods, HotKey = Hotkey.DefaultKey;
    public static bool StreamOff, StreamOn, AppOff; // automatic triggers, all off until switched on in Settings
    public static string TriggerApp = ""; // program paths separated by '|' (paths never contain it); '*' in front = disabled
    public static string[] Apps(string list) { return list.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries); }
    public static long PadCombo = Pad.DefaultCombo;
    public static int ThemeMode; // 0 System, 1 Night, 2 Day
    public static int Scale;     // streamed screen scale in percent, 0 = Windows default
    public static bool Oled;     // pure black in Night mode
    public static bool CloseKeeps; // the window's X hides to the tray instead of exiting
    public static bool Warn; // countdown with Cancel before the shortcut, an app or a timer turns the screen off
    public static int WarnSecs = 10; // 1 to 60
    public static bool QuickOff = true; // black cover the moment the screen is told to turn off
    // Home timers, in seconds. OffRepeat: off again every time the screen has been on this long. OnAfterOn: on again after this long off.
    public static int OffAfter = 1800, OnAfter = 3600;
    public static bool OffRepeat, OnAfterOn; // never saved: both start off after a restart, so a loop can't come back by itself
    public const int RepeatMin = 30; // shortest off time while Repeat is on
    public static bool HideDetails, HideWarnings; // Appearance: no "Details" links, no yellow notes
    public const int TimerMax = 99 * 3600 + 59 * 60 + 59;
    // Where the window was left. Empty = never moved: open centered.
    public static System.Drawing.Rectangle Place;
    public static bool PlaceMax, MenuFolded;
    // The first-run "add to Steam" steps show once per installed build: the installer deletes the value,
    // and a new portable exe has another time stamp.
    const string GuideKey = @"HKEY_CURRENT_USER\Software\ScreenOff";
    static string Build { get { return File.GetLastWriteTimeUtc(Application.ExecutablePath).Ticks.ToString(); } }
    public static bool GuideSeen
    {
        get { return Build.Equals(Microsoft.Win32.Registry.GetValue(GuideKey, "Guide", null)); }
        set { if (value) Microsoft.Win32.Registry.SetValue(GuideKey, "Guide", Build); }
    }
    // Per monitor, keyed by its Windows device path: turns off with ScreenOff (missing = default), and a custom name.
    public static readonly Dictionary<string, bool> MonOff = new Dictionary<string, bool>();
    public static readonly Dictionary<string, string> MonName = new Dictionary<string, string>();

    public static void Load()
    {
        try
        {
            foreach (var line in File.ReadAllLines(FilePath))
            {
                if (line.StartsWith("app=")) { TriggerApp = line.Substring(4); continue; }
                if (line.StartsWith("window=")) // x,y,width,height: x and y are negative on a screen left of or above the main one
                {
                    var n = line.Substring(7).Split(',');
                    int x, y, w, h;
                    if (n.Length == 4 && int.TryParse(n[0], out x) && int.TryParse(n[1], out y) && int.TryParse(n[2], out w) && int.TryParse(n[3], out h) && w > 0 && h > 0)
                        Place = new System.Drawing.Rectangle(x, y, w, h);
                    continue;
                }
                if (line.StartsWith("mon="))
                {
                    var m = line.Substring(4).Split(new[] { '|' }, 3); // off|id|name: names may contain '|', ids never do
                    if (m.Length == 3 && m[1] != "")
                    {
                        if (m[0] != "") MonOff[m[1]] = m[0] == "1";
                        if (m[2] != "") MonName[m[1]] = m[2];
                    }
                    continue;
                }
                var kv = line.Split('=');
                long pad;
                if (kv.Length == 2 && kv[0] == "pad") { if (long.TryParse(kv[1], out pad)) PadCombo = pad; continue; }
                int v;
                if (kv.Length != 2 || !int.TryParse(kv[1], out v) || v < 0) continue;
                if (kv[0] == "width") Width = v;
                else if (kv[0] == "height") Height = v;
                else if (kv[0] == "hz") Hz = v;
                else if (kv[0] == "accent") Accent = v;
                else if (kv[0] == "hotmods") HotMods = v;
                else if (kv[0] == "hotkey") HotKey = v;
                else if (kv[0] == "streamoff") StreamOff = v == 1;
                else if (kv[0] == "streamon") StreamOn = v == 1;
                else if (kv[0] == "appoff") AppOff = v == 1;
                else if (kv[0] == "theme" && v <= 2) ThemeMode = v;
                else if (kv[0] == "oled") Oled = v == 1;
                else if (kv[0] == "scale") Scale = v;
                else if (kv[0] == "closekeeps") CloseKeeps = v == 1;
                else if (kv[0] == "warn") Warn = v == 1;
                else if (kv[0] == "quickoff") QuickOff = v == 1;
                else if (kv[0] == "warnsecs") WarnSecs = Math.Max(1, Math.Min(60, v));
                else if (kv[0] == "offafter") OffAfter = Math.Max(1, Math.Min(TimerMax, v));
                else if (kv[0] == "onafter") OnAfter = Math.Max(1, Math.Min(TimerMax, v));
                else if (kv[0] == "hidedetails") HideDetails = v == 1;
                else if (kv[0] == "hidewarnings") HideWarnings = v == 1;
                else if (kv[0] == "windowmax") PlaceMax = v == 1;
                else if (kv[0] == "menufolded") MenuFolded = v == 1;
            }
        }
        catch { } // missing or unreadable file: defaults
        if (!Hotkey.Valid(HotMods, HotKey)) { HotMods = Hotkey.DefaultMods; HotKey = Hotkey.DefaultKey; }
        if (!Pad.Valid(PadCombo)) PadCombo = Pad.DefaultCombo;
    }

    public static void Save()
    {
        try
        {
            var lines = new List<string> { "width=" + Width, "height=" + Height, "hz=" + Hz, "accent=" + Accent,
                "hotmods=" + HotMods, "hotkey=" + HotKey, "streamoff=" + (StreamOff ? 1 : 0), "streamon=" + (StreamOn ? 1 : 0),
                "appoff=" + (AppOff ? 1 : 0), "pad=" + PadCombo, "theme=" + ThemeMode, "oled=" + (Oled ? 1 : 0), "scale=" + Scale, "closekeeps=" + (CloseKeeps ? 1 : 0), "warn=" + (Warn ? 1 : 0),
                "quickoff=" + (QuickOff ? 1 : 0), "warnsecs=" + WarnSecs, "offafter=" + OffAfter, "onafter=" + OnAfter, "hidedetails=" + (HideDetails ? 1 : 0), "hidewarnings=" + (HideWarnings ? 1 : 0),
                "windowmax=" + (PlaceMax ? 1 : 0), "menufolded=" + (MenuFolded ? 1 : 0), "app=" + TriggerApp };
            if (Place.Width > 0) lines.Add("window=" + Place.X + "," + Place.Y + "," + Place.Width + "," + Place.Height);
            var ids = new HashSet<string>(MonOff.Keys);
            ids.UnionWith(MonName.Keys);
            foreach (var id in ids)
            {
                bool off;
                string name;
                MonName.TryGetValue(id, out name);
                lines.Add("mon=" + (MonOff.TryGetValue(id, out off) ? (off ? "1" : "0") : "") + "|" + id + "|" + name);
            }
            File.WriteAllLines(FilePath, lines);
        }
        catch { }
    }
}

// The on/off shortcut. Modifier bits match RegisterHotKey: Alt 1, Ctrl 2, Shift 4.
static class Hotkey
{
    public const int DefaultMods = 1 | 2, DefaultKey = (int)Keys.B;

    // Needs Ctrl or Alt (so typing can't trigger it), unless it is a function key.
    public static bool Valid(int mods, int key)
    {
        var k = (Keys)key;
        if (k == Keys.None || k == Keys.ControlKey || k == Keys.ShiftKey || k == Keys.Menu || k == Keys.LWin || k == Keys.RWin) return false;
        if (key < 1 || key > 254 || mods < 0 || mods > 7) return false;
        return (mods & 3) != 0 || (k >= Keys.F1 && k <= Keys.F24);
    }

    public static string Text(int mods, int key)
    {
        var name = key >= (int)Keys.D0 && key <= (int)Keys.D9 ? ((char)key).ToString() : ((Keys)key).ToString();
        return ((mods & 2) != 0 ? "Ctrl+" : "") + ((mods & 1) != 0 ? "Alt+" : "") + ((mods & 4) != 0 ? "Shift+" : "") + name;
    }

    // Registering these would succeed and take them away from every program, so they are checked by hand.
    static readonly string[] Common =
    {
        "Ctrl+A=Select all", "Ctrl+C=Copy", "Ctrl+V=Paste", "Ctrl+X=Cut", "Ctrl+Z=Undo", "Ctrl+Y=Redo", "Ctrl+S=Save",
        "Ctrl+F=Find", "Ctrl+N=New", "Ctrl+O=Open", "Ctrl+P=Print", "Ctrl+T=New tab", "Ctrl+W=Close tab",
        "Ctrl+Tab=Next tab", "Ctrl+Shift+Tab=Previous tab", "Ctrl+Escape=Start menu", "Ctrl+Shift+Escape=Task Manager",
        "Ctrl+Alt+Delete=Windows security screen", "Alt+Tab=Switch windows", "Alt+Escape=Cycle windows",
        "Alt+F4=Close window", "Alt+Space=Window menu", "F1=Help", "F5=Refresh", "F11=Full screen", "F12=Developer tools"
    };

    // Why the combination is already taken by something Windows would not report; null if nothing was found.
    public static string Conflict(int mods, int key)
    {
        var text = Text(mods, key);
        foreach (var entry in Common)
            if (entry.StartsWith(text + "=", StringComparison.OrdinalIgnoreCase))
                return text + " is already used for \"" + entry.Substring(text.Length + 1) + "\" in Windows and most programs. Pick another combination.";

        // Desktop and Start menu shortcuts can have their own "Shortcut key".
        foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory,
                                       Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.CommonStartMenu })
        {
            var link = FindLink(Environment.GetFolderPath(folder), mods, key);
            if (link != null)
                return text + " is already the shortcut key of \"" + Path.GetFileNameWithoutExtension(link) + "\":\n" + link
                    + "\n\nPick another combination, or clear \"Shortcut key\" in that shortcut's Properties.";
        }
        return null;
    }

    // First .lnk in the folder or below it that uses the combination.
    public static string FindLink(string folder, int mods, int key)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null || !Directory.Exists(folder)) return null;
        object shell = Activator.CreateInstance(shellType);
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.Count > 0)
        {
            var dir = pending.Pop();
            try
            {
                foreach (var file in Directory.GetFiles(dir, "*.lnk"))
                {
                    try
                    {
                        object lnk = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { file });
                        var used = lnk.GetType().InvokeMember("Hotkey", System.Reflection.BindingFlags.GetProperty, null, lnk, null) as string;
                        if (SameKeys(used, mods, key)) return file;
                    }
                    catch { } // a broken shortcut can't hold a key
                }
                foreach (var sub in Directory.GetDirectories(dir))
                    if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0) pending.Push(sub);
            }
            catch { } // folder we may not read
        }
        return null;
    }

    // Shortcut files report keys as text such as "Alt+Ctrl+B", in any modifier order.
    public static bool SameKeys(string used, int mods, int key)
    {
        if (string.IsNullOrEmpty(used)) return false;
        var parts = used.Split('+');
        int m = 0;
        for (int i = 0; i < parts.Length - 1; i++)
            m |= parts[i] == "Alt" ? 1 : parts[i] == "Ctrl" ? 2 : parts[i] == "Shift" ? 4 : 8;
        return m == mods && string.Equals(parts[parts.Length - 1], Text(0, key), StringComparison.OrdinalIgnoreCase);
    }
}

// Hidden window that receives the global hotkey.
class HotkeyWindow : NativeWindow
{
    readonly Action onHotkey;
    public HotkeyWindow(Action onHotkey)
    {
        this.onHotkey = onHotkey;
        CreateHandle(new CreateParams());
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY) onHotkey();
        base.WndProc(ref m);
    }
}

// Fallback: black, click-through, always-on-top window that screen capture cannot see.
class Blackout : Form
{
    public bool ExcludedFromCapture { get; private set; }

    public Blackout(Rectangle bounds)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = bounds;
        BackColor = Color.Black;
        ShowInTaskbar = false;
        TopMost = true;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE |
                          Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetLayeredWindowAttributes(Handle, 0, 255, Native.LWA_ALPHA);
        ExcludedFromCapture = Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
    }

    public void KeepOnTop()
    {
        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }
}

static class Brightness
{
    public static int? Get()
    {
        try
        {
            using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                foreach (ManagementObject o in s.Get())
                    return Convert.ToInt32(o["CurrentBrightness"]);
        }
        catch { }
        return null;
    }

    public static void Set(int value)
    {
        try
        {
            using (var s = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                foreach (ManagementObject o in s.Get())
                    o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)value });
        }
        catch { }
    }
}

static class Native
{
    public const int WM_HOTKEY = 0x0312;
    public const uint MOD_NOREPEAT = 0x4000;
    public const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80,
                     WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    public const uint LWA_ALPHA = 0x2;
    public const uint WDA_EXCLUDEFROMCAPTURE = 0x11;
    public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
    public const uint SDC_TOPOLOGY_INTERNAL = 0x1, SDC_TOPOLOGY_EXTERNAL = 0x8, SDC_APPLY = 0x80;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);
    [DllImport("user32.dll")] public static extern bool SetLayeredWindowAttributes(IntPtr hWnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] public static extern int QueryDisplayConfig(uint flags, ref uint paths, byte[] pathArray, ref uint modes, byte[] modeArray, IntPtr topology);
    [DllImport("user32.dll")] public static extern int DisplayConfigGetDeviceInfo(byte[] packet);
    [DllImport("user32.dll")] public static extern int DisplayConfigSetDeviceInfo(byte[] packet);
    [DllImport("user32.dll")] public static extern int SetDisplayConfig(uint numPaths, IntPtr paths, uint numModes, IntPtr modes, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int ChangeDisplaySettingsExW(string device, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettingsW(string device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevicesW(string device, uint index, ref DISPLAY_DEVICE dd, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] public static extern int CM_Get_Device_Interface_List_SizeW(out uint len, ref Guid g, IntPtr dev, uint flags);
    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] public static extern int CM_Get_Device_Interface_ListW(ref Guid g, IntPtr dev, char[] buf, uint len, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr template);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    public delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern IntPtr SetWindowsHookExW(int id, LowLevelKeyboardProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandleW(string name);
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr process);

    // In the tray ScreenOff only waits for the shortcut, so hand its idle memory back to Windows.
    public static void Trim()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        EmptyWorkingSet(System.Diagnostics.Process.GetCurrentProcess().Handle);
    }
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool DeviceIoControl(IntPtr h, uint code, byte[] inBuf, int inLen, byte[] outBuf, int outLen, out int returned, IntPtr overlapped);
}

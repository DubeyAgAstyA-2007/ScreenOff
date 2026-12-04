// ScreenOff: really turn the laptop screen off while Steam Remote Play keeps streaming.
//
// Default shortcut Ctrl+Alt+B (changeable in Settings):
//   once                       -> laptop screen OFF
//   twice quickly   -> laptop screen back ON (a single stray press does nothing)
//
// Screen OFF (needs the SudoVDA virtual display driver, installed with Apollo):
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

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "/driver") { Driver.RunElevated(args); return; }

        bool created;
        using (var mutex = new Mutex(true, "SteamRemotePlayScreenOff", out created))
        {
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "SteamRemotePlayScreenOffShow");
            if (!created) { show.Set(); return; } // already running: ask it to show its window
            Native.SetProcessDPIAware();
            Settings.Load();
            Application.EnableVisualStyles();
            Application.Run(new App(Array.IndexOf(args, "/boot") >= 0, show));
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
    bool isOff, usingVirtual, busy;
    public bool DriverBusy; // the screen must not switch while the driver is being replaced
    public bool IsOff { get { return isOff; } }
    public static string HotkeyText { get { return Hotkey.Text(Settings.HotMods, Settings.HotKey); } }
    DateTime lastPress = DateTime.MinValue;
    readonly MainWindow window;

    public App(bool boot, EventWaitHandle show)
    {
        window = new MainWindow(this);
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open ScreenOff", null, delegate { window.Reveal(); });
        menu.Items.Add("Turn laptop screen off", null, delegate { if (!isOff) TurnOff(); });
        menu.Items.Add("Turn laptop screen on...", null, delegate { if (isOff && Confirm("Turn the laptop screen back ON?")) TurnOn(); });
        menu.Items.Add("Exit", null, delegate { ExitApp(); });

        tray = new NotifyIcon
        {
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application,
                        ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += delegate { window.Reveal(); };

        hotkeyWindow = new HotkeyWindow(OnHotkey);
        UpdateTrayText();
        if (!RegisterHotkey())
            MessageBox.Show(HotkeyText + " is already used by another program. Pick another shortcut in Settings.", "ScreenOff");

        guardTimer.Interval = 1000;
        guardTimer.Tick += delegate { Guard(); };

        // Shutdown/restart/sign-out: leave Windows on the laptop screen. SessionEnded (not SessionEnding),
        // so a cancelled shutdown doesn't reveal the screen.
        Microsoft.Win32.SystemEvents.SessionEnded += delegate { if (isOff) TurnOn(); };

        // Launched at Windows sign-in: always the laptop screen, even after a power cut or fast startup.
        if (boot && VirtualDisplay.Open()) VirtualDisplay.SwitchBack();

        // Restarted while the screen was off? Stay off.
        if (VirtualDisplay.Open() && VirtualDisplay.VirtualAttached() && !VirtualDisplay.InternalAttached())
        {
            VirtualDisplay.StartPing();
            usingVirtual = true;
            isOff = true;
            guardTimer.Start();
        }
        else
        {
            RestoreSavedBrightness();
            tray.ShowBalloonTip(3000, "ScreenOff running",
                HotkeyText + " turns the laptop screen off. Press it twice quickly to turn it back on.", ToolTipIcon.Info);
        }

        window.SetState(isOff);
        var handle = window.Handle; // needed for BeginInvoke before the window is first shown
        ThreadPool.RegisterWaitForSingleObject(show, delegate { window.BeginInvoke(new Action(window.Reveal)); }, null, -1, false);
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
            return Hotkey.Text(mods, key) + " is already registered. Pick another combination.";
        }
        Settings.Save();
        UpdateTrayText();
        return null;
    }

    void UpdateTrayText()
    {
        var text = "ScreenOff - " + HotkeyText + ": off, twice: on";
        tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
    }

    public void ToggleFromWindow()
    {
        if (busy || DriverBusy) return;
        if (!isOff) TurnOff();
        else if (Confirm("Turn the laptop screen back ON?")) TurnOn();
    }

    public bool ApplyMode() { return isOff && usingVirtual && VirtualDisplay.ApplyMode(); }

    void OnHotkey()
    {
        if (busy || DriverBusy) return;
        if (!isOff) { TurnOff(); return; }

        // Turning ON needs two presses within DOUBLE_PRESS_MS, so one stray press can't reveal the screen.
        var now = DateTime.Now;
        if ((now - lastPress).TotalMilliseconds <= DOUBLE_PRESS_MS)
        {
            lastPress = DateTime.MinValue;
            TurnOn();
        }
        else lastPress = now;
    }

    void TurnOff()
    {
        if (DriverBusy) return;
        busy = true;
        try
        {
            SaveAndZeroBrightness();
            string error;
            if (VirtualDisplay.SwitchTo(out error))
            {
                usingVirtual = true;
            }
            else
            {
                tray.ShowBalloonTip(4000, "ScreenOff", "Virtual display failed (" + error + "). Using a black cover instead.", ToolTipIcon.Warning);
                BlackoutOn();
                usingVirtual = false;
            }
            isOff = true;
            window.SetState(true);
            guardTimer.Start();
        }
        finally { busy = false; }
    }

    public void TurnOn()
    {
        busy = true;
        try
        {
            guardTimer.Stop();
            if (usingVirtual) VirtualDisplay.SwitchBack();
            else BlackoutOff();
            RestoreSavedBrightness();
            isOff = false;
            window.SetState(false);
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
                if (VirtualDisplay.InternalAttached() || !VirtualDisplay.VirtualAttached())
                {
                    Brightness.Set(0);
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
        if (current.HasValue && current.Value > 0 && !File.Exists(SaveFile))
            File.WriteAllText(SaveFile, current.Value.ToString());
        Brightness.Set(0);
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
        foreach (var screen in Screen.AllScreens)
        {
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

    void ExitApp()
    {
        if (isOff && !Confirm("Exiting turns the laptop screen back ON. Exit anyway?")) return;
        if (isOff) TurnOn();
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
    const string VirtualAdapterName = "SudoMaker Virtual Display Adapter";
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
    public static bool VirtualAttached() { bool i, v; Attached(out i, out v); return v; }

    public static bool SwitchTo(out string error)
    {
        error = null;
        if (!Open()) { error = "driver not found"; return false; }
        StartPing();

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
            for (int i = 0; i < 40 && !VirtualAttached(); i++) Thread.Sleep(100);
        }

        // "Second screen only": the laptop panel turns off, the virtual monitor stays on.
        int r = Native.SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, Native.SDC_APPLY | Native.SDC_TOPOLOGY_EXTERNAL);
        if (r != 0 || InternalAttached())
        {
            error = "could not switch displays (error " + r + ")";
            return false;
        }
        ApplyMode(); // Windows may restore an older remembered mode for this monitor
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
        if (w == 0) return false; // ScreenOff restarted while off: laptop mode unknown
        for (uint i = 0; ; i++)
        {
            var d = new Native.DISPLAY_DEVICE();
            d.cb = Marshal.SizeOf(d);
            if (!Native.EnumDisplayDevicesW(null, i, ref d, 0)) return false;
            if ((d.StateFlags & 1) == 0 || d.DeviceString != VirtualAdapterName) continue;
            var dm = new Native.DEVMODE();
            dm.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
            dm.dmFields = 0x80000 | 0x100000 | 0x400000; // width, height, frequency
            dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmDisplayFrequency = hz;
            return Native.ChangeDisplaySettingsExW(d.DeviceName, ref dm, IntPtr.Zero, 1 /*CDS_UPDATEREGISTRY*/, IntPtr.Zero) == 0;
        }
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
        Native.SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, Native.SDC_APPLY | Native.SDC_TOPOLOGY_INTERNAL);
        Ioctl(IOCTL_REMOVE, MonitorGuid.ToByteArray(), null);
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

    public static void Load()
    {
        try
        {
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var kv = line.Split('=');
                int v;
                if (kv.Length != 2 || !int.TryParse(kv[1], out v) || v < 0) continue;
                if (kv[0] == "width") Width = v;
                else if (kv[0] == "height") Height = v;
                else if (kv[0] == "hz") Hz = v;
                else if (kv[0] == "accent") Accent = v;
                else if (kv[0] == "hotmods") HotMods = v;
                else if (kv[0] == "hotkey") HotKey = v;
            }
        }
        catch { } // missing or unreadable file: defaults
        if (!Hotkey.Valid(HotMods, HotKey)) { HotMods = Hotkey.DefaultMods; HotKey = Hotkey.DefaultKey; }
    }

    public static void Save()
    {
        try
        {
            File.WriteAllLines(FilePath, new[] { "width=" + Width, "height=" + Height, "hz=" + Hz, "accent=" + Accent,
                "hotmods=" + HotMods, "hotkey=" + HotKey });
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

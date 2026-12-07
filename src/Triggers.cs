// Automatic triggers: Steam Remote Play sessions, a chosen app starting, and a controller button combo.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

// Follows Steam's console log for Remote Play session changes.
// shortcut: relies on Steam's wording "Session state X -> Streaming"; the UI marks it Experimental. Switch if Steam adds an API.
static class SteamLog
{
    static string path;
    static long offset = -1; // -1 = not read yet: skip everything already in the file
    static string partial = "";
    static bool streaming;

    static string LogPath()
    {
        var steam = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        return steam == null ? null : Path.Combine(steam.Replace('/', '\\'), @"logs\console_log.txt");
    }

    // +1 when a stream starts, -1 when it stops, 0 otherwise. Called once a second.
    public static int Poll()
    {
        if (path == null) path = LogPath();
        if (path == null) return 0;
        try
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = f.Length;
                if (offset < 0) { offset = len; return 0; }
                if (len < offset) { offset = 0; partial = ""; } // Steam started a new log
                if (len == offset) return 0;
                var bytes = new byte[Math.Min(len - offset, 1 << 20)];
                f.Seek(offset, SeekOrigin.Begin);
                int n = f.Read(bytes, 0, bytes.Length);
                offset += n;
                return Feed(Encoding.UTF8.GetString(bytes, 0, n));
            }
        }
        catch { return 0; } // Steam not installed, or the log is being rotated
    }

    // Takes newly appended text (may end mid-line) and reports the net change of the streaming state.
    public static int Feed(string text)
    {
        var lines = (partial + text).Split('\n');
        partial = lines[lines.Length - 1]; // incomplete last line waits for the rest
        bool was = streaming;
        for (int i = 0; i < lines.Length - 1; i++)
        {
            var line = lines[i].TrimEnd('\r');
            if (line.Contains("Session state ") && line.EndsWith("-> Streaming")) streaming = true;
            else if (line.Contains("Session state ") && (line.Contains("Streaming -> ") || line.EndsWith("-> Idle"))) streaming = false;
            else if (line.Contains("Client version:")) streaming = false; // Steam restarted: no stream survives that
        }
        return streaming == was ? 0 : streaming ? 1 : -1;
    }

    public static void Reset() { offset = -1; partial = ""; streaming = false; path = null; }
}

// Notices when the chosen program starts.
// shortcut: matches by file name only (any game.exe counts); compare full paths if that ever misfires.
static class AppWatch
{
    // Per program name: was it running at the last check? A program already open when ScreenOff starts does not count.
    static readonly Dictionary<string, bool> wasRunning = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

    // exes: paths separated by '|', a leading '*' marks a disabled one. The name of an enabled one that has just started, else null.
    public static string Started(string exes)
    {
        string any = null;
        foreach (var exe in Settings.Apps(exes))
        {
            string name = Path.GetFileNameWithoutExtension(exe.TrimStart('*'));
            if (exe.StartsWith("*")) { wasRunning.Remove(name); continue; } // disabled in the list: ignored until enabled again
            var procs = Process.GetProcessesByName(name);
            bool running = procs.Length > 0, was;
            foreach (var p in procs) p.Dispose();
            if (!wasRunning.TryGetValue(name, out was)) was = true; // newly added to the list: wait for its next start
            if (running && !was) any = name;
            wasRunning[name] = running;
        }
        return any;
    }

    public static void Reset() { wasRunning.Clear(); }
}

// Controllers. Xbox-style pads (and the virtual ones Steam creates for Remote Play) through XInput;
// every other game controller (PlayStation, Switch, generic, extra or custom buttons) through Windows' game controller API.
// A combo is one long: bits 0-15 XInput buttons (LT/RT use XInput's two unused bits), 16-47 other
// controllers' buttons 1-32, 48-51 their D-pad, 52-59 stick pushes (left stick up/down/left/right, then the right stick).
static class Pad
{
    public const long DefaultCombo = 0x20 | 0x10; // View + Menu
    public const long LT = 0x400, RT = 0x800;
    public static readonly long[] Bits = { 0x100, 0x200, LT, RT, 0x20, 0x10, 0x40, 0x80, 0x1000, 0x2000, 0x4000, 0x8000, 0x1, 0x2, 0x4, 0x8 };
    public static readonly string[] Names = { "LB", "RB", "LT", "RT", "View", "Menu", "LS", "RS", "A", "B", "X", "Y", "D-pad up", "D-pad down", "D-pad left", "D-pad right" };
    static readonly string[] PovNames = { "D-pad up", "D-pad down", "D-pad left", "D-pad right" };
    static readonly string[] StickNames = { "Left stick up", "Left stick down", "Left stick left", "Left stick right",
        "Right stick up", "Right stick down", "Right stick left", "Right stick right" };
    public const int LeftStick = 52, RightStick = 56;
    const long Sticks = 0xFFL << 52, Allowed = (1L << 60) - 1;
    const int Push = 20000; // about 60% of the way: a resting or drifting stick never counts
    static readonly int[,] rest = new int[16, 4]; // other controllers' axes at rest (a trigger axis rests at an end, not the middle)
    static readonly bool[] restKnown = new bool[16];
    static int connected = 0xF, joyConnected = 0xFFFF, tick;
    static readonly bool[] joySkip = new bool[16];

    public static string Text(long combo)
    {
        var parts = new List<string>();
        for (int i = 0; i < Bits.Length; i++) if ((combo & Bits[i]) != 0) parts.Add(Names[i]);
        for (int b = 0; b < 32; b++) if ((combo & (1L << (16 + b))) != 0) parts.Add("Button " + (b + 1));
        for (int d = 0; d < 4; d++) if ((combo & (1L << (48 + d))) != 0) parts.Add(PovNames[d]);
        for (int d = 0; d < 8; d++) if ((combo & (1L << (52 + d))) != 0) parts.Add(StickNames[d]);
        return string.Join(" + ", parts.ToArray());
    }

    public static int Count(long combo) { int n = 0; for (; combo != 0; combo &= combo - 1) n++; return n; }
    public static bool Valid(long combo) { return Count(combo) >= 2 && (combo & ~Allowed) == 0; }

    // A pad that speaks XInput can also show up as a generic controller: keep only its XInput names (and the sticks).
    public static long Clean(long held) { return (held & 0xFFFF) != 0 ? held & (0xFFFF | Sticks) : held; }

    // A stick, centred at 0 with up positive. Diagonals hold two directions.
    public static long Stick(int x, int y, int first)
    {
        long r = 0;
        if (y > Push) r |= 1L << first;
        if (y < -Push) r |= 1L << (first + 1);
        if (x < -Push) r |= 1L << (first + 2);
        if (x > Push) r |= 1L << (first + 3);
        return r;
    }

    // Buttons held on any controller. Empty slots are re-checked only every 2 s: polling them is slow.
    public static long Buttons()
    {
        bool rescan = tick++ % 40 == 0;
        long held = 0;
        for (int i = 0; i < 4; i++)
        {
            if (!rescan && (connected & (1 << i)) == 0) continue;
            XINPUT_STATE s;
            if (XInputGetState(i, out s) == 0)
            {
                connected |= 1 << i;
                held |= (uint)(s.wButtons & 0xF3FF);
                if (s.bLeftTrigger > 128) held |= LT;
                if (s.bRightTrigger > 128) held |= RT;
                held |= Stick(s.sThumbLX, s.sThumbLY, LeftStick) | Stick(s.sThumbRX, s.sThumbRY, RightStick);
            }
            else connected &= ~(1 << i);
        }
        for (int j = 0; j < 16; j++)
        {
            if (!rescan && (joyConnected & (1 << j)) == 0) continue;
            var info = new JOYINFOEX { dwSize = Marshal.SizeOf(typeof(JOYINFOEX)), dwFlags = 0xFF }; // JOY_RETURNALL
            if (joyGetPosEx(j, ref info) != 0) { joyConnected &= ~(1 << j); restKnown[j] = false; continue; }
            if (rescan)
            {
                // Microsoft and Valve pads are already read through XInput, with proper names.
                var caps = new JOYCAPS();
                joySkip[j] = joyGetDevCaps(j, ref caps, Marshal.SizeOf(typeof(JOYCAPS))) == 0 && (caps.wMid == 0x045E || caps.wMid == 0x28DE);
            }
            joyConnected |= 1 << j;
            if (joySkip[j]) continue;
            held |= (long)(uint)info.dwButtons << 16;
            held |= Pov(info.dwPOV);
            // shortcut: left stick on X/Y and right stick on Z/R, the usual layout (PlayStation pads); a pad that differs shows other directions.
            int[] axis = { info.dwXpos, info.dwYpos, info.dwZpos, info.dwRpos };
            if (!restKnown[j]) { for (int a = 0; a < 4; a++) rest[j, a] = axis[a]; restKnown[j] = true; }
            for (int a = 0; a < 4; a++) axis[a] = Math.Abs(axis[a] - rest[j, a]) > Push ? axis[a] - 32767 : 0;
            held |= Stick(axis[0], -axis[1], LeftStick) | Stick(axis[2], -axis[3], RightStick); // down is positive here
        }
        return held;
    }

    // D-pad angle in hundredths of a degree, 0xFFFF when centred; diagonals hold two directions.
    public static long Pov(int pov)
    {
        if (pov < 0 || pov >= 36000) return 0;
        long r = 0;
        if (pov >= 31500 || pov <= 4500) r |= 1L << 48;
        if (pov >= 13500 && pov <= 22500) r |= 1L << 49;
        if (pov >= 22500 && pov <= 31500) r |= 1L << 50;
        if (pov >= 4500 && pov <= 13500) r |= 1L << 51;
        return r;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct XINPUT_STATE
    {
        public int dwPacketNumber;
        public ushort wButtons;
        public byte bLeftTrigger, bRightTrigger;
        public short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct JOYINFOEX
    {
        public int dwSize, dwFlags, dwXpos, dwYpos, dwZpos, dwRpos, dwUpos, dwVpos, dwButtons, dwButtonNumber, dwPOV, dwReserved1, dwReserved2;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct JOYCAPS
    {
        public ushort wMid, wPid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname;
        public int wXmin, wXmax, wYmin, wYmax, wZmin, wZmax, wNumButtons, wPeriodMin, wPeriodMax,
            wRmin, wRmax, wUmin, wUmax, wVmin, wVmax, wCaps, wMaxAxes, wNumAxes, wMaxButtons;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szRegKey;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szOEMVxD;
    }

    [DllImport("xinput1_4.dll")] static extern int XInputGetState(int user, out XINPUT_STATE state);
    [DllImport("winmm.dll")] static extern int joyGetPosEx(int id, ref JOYINFOEX info);
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "joyGetDevCapsW")] static extern int joyGetDevCaps(int id, ref JOYCAPS caps, int size);
}
